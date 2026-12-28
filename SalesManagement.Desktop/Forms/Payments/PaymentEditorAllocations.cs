using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Purchasing;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed partial class PaymentEditor
{
    private async Task PurposeChangedAsync()
    {
        if (_applying || !CanEdit || _purpose.SelectedValue is not short purpose || purpose == _purposeValue) return;
        if (HasAllocationInput() && !_confirm("Đổi mục đích sẽ bỏ các khoản phân bổ hiện tại. Tiếp tục?"))
        {
            _applying = true;
            _purpose.SelectedValue = _purposeValue;
            _applying = false;
            return;
        }
        _purposeValue = purpose;
        _partnerValue = null;
        _loadedPartnerPurpose = null;
        _applying = true;
        BindChoices(_partner, [], null, "Đối tác", !IsDebt);
        RenderDebts([], [], false);
        _applying = false;
        MarkEdited();
        if (_connected) await RunAsync(async ct =>
        {
            await ReadPartnerChoicesAsync(ct);
            _notice.Text = "Chọn đối tác và quỹ cho mục đích mới.";
        });
    }

    private void PartnerChanged()
    {
        ApplyToolTips();
        if (_applying || !CanEdit) return;
        long? partner = _partner.SelectedValue is long id && id > 0 ? id : null;
        if (partner == _partnerValue) return;
        if (HasAllocationInput() && !_confirm("Đổi đối tác sẽ bỏ các khoản phân bổ hiện tại. Tiếp tục?"))
        {
            _applying = true;
            if (_partnerValue is { } previous) _partner.SelectedValue = previous;
            else if (IsDebt) _partner.SelectedIndex = -1;
            else _partner.SelectedValue = 0L;
            _applying = false;
            return;
        }
        _partnerValue = partner;
        RenderDebts([], [], false);
        MarkEdited();
    }

    private bool HasAllocationInput() => _debts.Rows.Cast<DataGridViewRow>().Any(row =>
        TryMoney(Convert.ToString(row.Cells[AllocatedColumn].Value), out var amount) && amount > 0);

    private async Task ReadPartnerChoicesAsync(CancellationToken ct)
    {
        var route = _purposeValue switch
        {
            1 => "partners?partnerRole=customer", 2 => "partners?partnerRole=supplier", _ => "partners"
        };
        var partners = await PurchaseUi.LookupAsync<PartnerResponse>(_session, route, ct);
        ct.ThrowIfCancellationRequested();
        _partners = partners.Select(p => new PurchaseChoice(p.Id, $"{p.Code} · {p.FullName}")).ToList();
        _applying = true;
        BindChoices(_partner, _partners, _partnerValue, "Đối tác", !IsDebt);
        _applying = false;
        _loadedPartnerPurpose = _purposeValue;
        ApplyToolTips();
    }

    private static void BindChoices(ComboBox box, IEnumerable<PurchaseChoice> items, long? selection,
        string caption, bool allowNone = false)
    {
        var list = items.ToList();
        if (allowNone) list.Insert(0, new(0, "Không chọn"));
        if (selection is { } id && list.All(item => item.Id != id)) list.Add(new(id, $"{caption} #{id}", Available: false));
        box.DataSource = list;
        box.SelectedValue = selection ?? (allowNone ? 0L : -1L);
    }

    private Task LoadDebtsAsync()
    {
        if (!_loadDebts.Enabled || _partnerValue is not { } partner || !TryReadAllocations(out var saved))
            return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var live = await ReadOpenDebtsAsync(partner, _purposeValue, ct);
            RenderDebts(live, saved, false);
            _notice.Text = live.Count == 0 ? "Không có khoản nợ còn dư đủ điều kiện." :
                $"Đã tải {live.Count:N0} khoản nợ. Các khoản phân bổ đã nhập được giữ lại.";
        });
    }

    private Task SuggestAsync()
    {
        if (!_fifo.Enabled || _partnerValue is not { } partner) return Task.CompletedTask;
        if (!TryMoney(_amount.Text, out var amount) || amount <= 0)
        {
            _notice.Text = "Nhập số tiền VND nguyên đồng lớn hơn 0 trước khi gợi ý FIFO.";
            return Task.CompletedTask;
        }
        if (!TryReadAllocations(out var old)) return Task.CompletedTask;
        if (old.Count > 0 && !_confirm("Thay phân bổ đang nhập bằng gợi ý FIFO từ máy chủ?")) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var result = await RequestAsync<PaymentAllocationSuggestion>(HttpMethod.Get,
                FormattableString.Invariant($"payments/fifo?partnerId={partner}&direction={_purposeValue}&amount={amount}&businessDate={BusinessDate:yyyy-MM-dd}"), null, ct);
            if (result.PartnerId != partner || result.Direction != _purposeValue || result.Amount != amount ||
                result.Allocations.Count is 0 or > 200 || result.Allocations.Any(item => item.Amount <= 0 || item.Amount > MaxVnd || decimal.Truncate(item.Amount) != item.Amount) ||
                result.Allocations.Select(item => item.DebtItemId).Distinct().Count() != result.Allocations.Count ||
                result.Allocations.Sum(item => item.Amount) != amount)
                throw new InvalidDataException("Unexpected FIFO response.");
            var live = await ReadOpenDebtsAsync(partner, _purposeValue, ct);
            if (!FitsOutstanding(live, result.Allocations))
            {
                RenderDebts(live, old, false);
                _notice.Text = "Dư nợ đã thay đổi. Kiểm tra lại trước khi dùng gợi ý FIFO.";
                return;
            }
            RenderDebts(live, result.Allocations, false);
            MarkEdited();
            _notice.Text = "Đã điền gợi ý FIFO. Kiểm tra hoặc điều chỉnh trước khi lưu nháp.";
        });
    }

    private async Task<IReadOnlyList<OpenDebtResponse>> ReadOpenDebtsAsync(long partner, short direction, CancellationToken ct)
    {
        var items = new List<OpenDebtResponse>();
        var ids = new HashSet<long>();
        for (var page = 1; ; page++)
        {
            var result = await RequestAsync<PagedResult<OpenDebtResponse>>(HttpMethod.Get,
                FormattableString.Invariant($"payments/open-debts?partnerId={partner}&direction={direction}&page={page}&pageSize=200"), null, ct);
            if (result.Items.Any(item => item.PartnerId != partner || item.Direction != direction ||
                item.OutstandingAmount <= 0 || !ids.Add(item.Id)))
                throw new InvalidDataException("Unexpected open debt response.");
            items.AddRange(result.Items);
            if (result.Items.Count == 0 || items.Count >= result.TotalCount) return items;
        }
    }

    private void RenderDebts(IReadOnlyList<OpenDebtResponse> live, IReadOnlyList<PaymentAllocationRequest> allocations, bool historical)
    {
        var applying = _applying;
        _applying = true;
        _openDebts = live;
        _debts.Rows.Clear();
        var amounts = allocations.ToDictionary(x => x.DebtItemId, x => x.Amount);
        foreach (var item in live)
        {
            var amount = amounts.GetValueOrDefault(item.Id);
            var source = item.SourceDocumentId is { } document ? $"Chứng từ #{document}" :
                item.SourceOpeningLineId is { } opening ? $"Đầu kỳ #{opening}" : "";
            AddDebtRow(item.Id, item.IssueDate.ToString("dd/MM/yyyy"), source, item.OutstandingAmount, amount);
            amounts.Remove(item.Id);
        }
        foreach (var missing in amounts)
            AddDebtRow(missing.Key, "", historical ? "" : "Không còn trong danh sách", null, missing.Value);
        _applying = applying;
        UpdateAmounts();
    }

    private void AddDebtRow(long id, string date, string source, decimal? outstanding, decimal amount)
    {
        var index = _debts.Rows.Add(id, date, source, outstanding is { } value ? PurchaseUi.Amount(value) : "—",
            amount > 0 ? PurchaseUi.Amount(amount) : "", "—");
        var row = _debts.Rows[index];
        row.Tag = new DebtRow(id, outstanding);
        row.Cells["PaymentDebtSource"].ToolTipText = source;
    }

    private void UpdateAmounts()
    {
        if (_applying) return;
        decimal sum = 0;
        foreach (DataGridViewRow row in _debts.Rows)
        {
            if (row.Tag is not DebtRow item) continue;
            TryMoney(Convert.ToString(row.Cells[AllocatedColumn].Value), out var allocation);
            sum += allocation <= MaxVnd ? allocation : 0;
            row.Cells["PaymentRemaining"].Value = item.Outstanding is { } amount ? PurchaseUi.Amount(amount - allocation) : "—";
        }
        TryMoney(_amount.Text, out var total);
        _unallocated.Text = !IsDebt || !IsDraft ? "" : $"Chưa phân bổ: {PaymentUi.Money((total <= MaxVnd ? total : 0) - sum)}";
    }

    private bool TryReadAllocations(out IReadOnlyList<PaymentAllocationRequest> allocations)
    {
        var result = new List<PaymentAllocationRequest>();
        allocations = result;
        if (!_debts.EndEdit()) return false;
        foreach (DataGridViewRow row in _debts.Rows)
        {
            if (row.Tag is not DebtRow item || Convert.ToString(row.Cells[AllocatedColumn].Value) is not { } text ||
                string.IsNullOrWhiteSpace(text)) continue;
            if (!TryMoney(text, out var amount))
            {
                _notice.Text = "Nhập tiền phân bổ VND nguyên đồng không âm.";
                return false;
            }
            if (amount > 0) result.Add(new(item.Id, amount));
        }
        return true;
    }

    private static bool FitsOutstanding(IReadOnlyList<OpenDebtResponse> live, IReadOnlyList<PaymentAllocationRequest> allocations)
    {
        var balances = live.ToDictionary(item => item.Id, item => item.OutstandingAmount);
        return allocations.All(item => balances.TryGetValue(item.DebtItemId, out var amount) && item.Amount <= amount);
    }

    private PaymentReview BuildReview(IReadOnlyList<OpenDebtResponse> live,
        IReadOnlyList<PaymentAllocationRequest> allocations, decimal? cash)
    {
        var balances = live.ToDictionary(item => item.Id, item => item.OutstandingAmount);
        return new(allocations.ToDictionary(item => item.DebtItemId,
            item => balances.TryGetValue(item.DebtItemId, out var amount) ? (decimal?)amount : null), cash);
    }

    private sealed record DebtRow(long Id, decimal? Outstanding);
}
