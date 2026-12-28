using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Returning;
using SalesManagement.Desktop.Forms.Purchasing;

namespace SalesManagement.Desktop.Forms.Returning;

internal sealed partial class ReturnEditor
{
    private void ApplyDocument(ReturnDocumentResponse? document, ReturnOriginResponse? source)
    {
        _applying = true;
        try
        {
            _document = document;
            _origin = source;
            _quote = null;
            _quoteStale = false;
            _dirty = false;
            _mustLookup = false;
            _heading.Text = document is null ? $"Lập phiếu · {Text}"
                : $"{document.Number ?? $"Phiếu #{document.Id}"} · {PurchaseUi.Status(document.Status)}";
            if (document is not null)
            {
                _date.Value = document.BusinessDate.ToDateTime(TimeOnly.MinValue);
                _note.Text = document.Note ?? "";
                if (document.Status != 0 && document.CashAccountId is { } cashId)
                {
                    var entry = new PurchaseChoice(cashId, $"Quỹ #{cashId} · {document.PaymentNumber ?? ""}");
                    PurchaseUi.Bind(_cash, [entry], nameof(PurchaseChoice.Caption));
                    _cash.SelectedItem = entry;
                }
            }
            RenderOriginHeading();
            FillRows(SavedQuantities(document));
            RenderAmounts();
        }
        finally { _applying = false; }
        UpdateActions();
    }

    private void ApplyOrigin(ReturnOriginResponse origin, IReadOnlyDictionary<long, string> quantities)
    {
        _applying = true;
        try
        {
            _origin = origin;
            RenderOriginHeading();
            FillRows(quantities);
            RenderAmounts();
        }
        finally { _applying = false; }
    }

    private void FillRows(IReadOnlyDictionary<long, string> quantities)
    {
        _grid.Rows.Clear();
        var saved = !_quoteStale && _document?.OriginalDocumentId == _origin?.Document.Id
            ? _document?.Lines.ToDictionary(line => line.OriginalLineId) : null;
        if (_origin is not null)
        {
            foreach (var line in _origin.Lines)
            {
                var quantity = quantities.GetValueOrDefault(line.Id);
                var detail = saved?.GetValueOrDefault(line.Id);
                var index = _grid.Rows.Add($"{line.ProductCode} · {line.ProductName}", line.UnitName,
                    PurchaseUi.Amount(line.Factor), PurchaseUi.Amount(line.QuantityEntered), PurchaseUi.Amount(line.QuantityBase),
                    PurchaseUi.Amount(line.QuantityBase - line.RemainingBase), PurchaseUi.Amount(line.RemainingBase),
                    quantity ?? "", detail is null ? "" : PurchaseUi.Amount(detail.NetAmount),
                    _canReadCost && detail?.CostAmount is { } cost ? PurchaseUi.Amount(cost) : "");
                var row = _grid.Rows[index];
                row.Tag = line.Id;
                row.Cells["ReturnProduct"].ToolTipText = $"{line.ProductCode} · {line.ProductName} · kho #{line.WarehouseId}";
                row.Cells["ReturnUnit"].ToolTipText = $"{line.UnitName} · hệ số {PurchaseUi.Amount(line.Factor)}";
                row.Cells["ReturnQuantity"].ToolTipText = $"Lượng trả theo đơn vị {line.UnitName}.";
                row.Cells["ReturnQuantity"].ReadOnly = line.RemainingBase == 0 && string.IsNullOrEmpty(quantity);
            }
        }
        else if (_document is not null)
        {
            foreach (var line in _document.Lines)
            {
                var index = _grid.Rows.Add($"{line.ProductCode} · {line.ProductName}", line.UnitName,
                    PurchaseUi.Amount(line.Factor), "", "", "", "", PurchaseUi.Entry(line.QuantityEntered),
                    PurchaseUi.Amount(line.NetAmount), _canReadCost && line.CostAmount is { } cost ? PurchaseUi.Amount(cost) : "");
                _grid.Rows[index].Tag = line.OriginalLineId;
                _grid.Rows[index].Cells["ReturnProduct"].ToolTipText = $"{line.ProductCode} · {line.ProductName} · kho #{line.WarehouseId}";
            }
        }
        if (_quote is not null) RenderLineAmounts(_quote.Lines);
    }

    private void RenderOriginHeading()
    {
        _originHeading.Text = _origin is { } origin
            ? $"Hóa đơn gốc {origin.Document.Number ?? $"#{origin.Document.Id}"} · {origin.Document.BusinessDate:dd/MM/yyyy} · " +
              $"{origin.Document.PartnerName ?? "Khách lẻ"} · {ReturnUi.Money(origin.Document.Total)}"
            : _document is { } document ? $"Hóa đơn gốc #{document.OriginalDocumentId} · {document.PartnerName ?? "Khách lẻ"}"
            : "Chọn hóa đơn gốc đã ghi sổ.";
    }

    private void RenderAmounts()
    {
        var document = _quoteStale ? null : _document;
        _outstanding.Text = $"{(_kind == "sale" ? "Phải thu gốc" : "Phải trả gốc")}: " +
            FormatMoney(_quote?.OriginalOutstandingAmount ?? _origin?.OutstandingAmount);
        _total.Text = $"Giá trị trả: {FormatMoney(_quote?.Total ?? document?.Total)}";
        _debt.Text = $"Giảm nợ: {FormatMoney(_quote?.DebtReduction ?? document?.DebtReduction)}";
        _refund.Text = $"{ReturnUi.CashCaption(_kind)} thực tế: {FormatMoney(_quote?.RefundAmount ?? document?.RefundAmount)}";
        _variance.Visible = _canReadCost && document?.PurchaseCostVariance is not null;
        _variance.Text = _canReadCost && document?.PurchaseCostVariance is { } variance
            ? $"Chênh lệch giá vốn: {ReturnUi.Money(variance)}" : "";
    }

    private static string FormatMoney(decimal? amount) => amount is { } value ? ReturnUi.Money(value) : "—";

    private void ApplyQuote(ReturnPreviewResponse quote)
    {
        _quote = quote;
        _quoteStale = false;
        RenderAmounts();
        RenderLineAmounts(quote.Lines);
    }

    private void RenderLineAmounts(IReadOnlyList<ReturnLineResponse> lines)
    {
        var priced = lines.ToDictionary(line => line.OriginalLineId);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var amount = row.Tag is long id ? priced.GetValueOrDefault(id) : null;
            row.Cells["ReturnNet"].Value = amount is null ? null : PurchaseUi.Amount(amount.NetAmount);
            row.Cells["ReturnCost"].Value = _canReadCost && amount?.CostAmount is { } cost ? PurchaseUi.Amount(cost) : null;
        }
    }

    private void MarkEdited()
    {
        if (_applying || !CanEdit) return;
        _dirty = true;
        _quoteStale = true;
        _quote = null;
        RenderAmounts();
        RenderLineAmounts([]);
        UpdateActions();
    }

    private Dictionary<long, string> ReadQuantities() => _grid.Rows.Cast<DataGridViewRow>()
        .Where(row => row.Tag is long).ToDictionary(row => (long)row.Tag!,
            row => Convert.ToString(row.Cells["ReturnQuantity"].Value) ?? "");

    private static IReadOnlyDictionary<long, string> SavedQuantities(ReturnDocumentResponse? document) =>
        document?.Lines.ToDictionary(line => line.OriginalLineId, line => PurchaseUi.Entry(line.QuantityEntered))
            ?? new Dictionary<long, string>();

    private void FocusQuantity()
    {
        if (_grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(row => !row.Cells["ReturnQuantity"].ReadOnly) is not { } row) return;
        _grid.CurrentCell = row.Cells["ReturnQuantity"];
        _grid.Focus();
    }

    private async Task LoadCashAsync(CancellationToken ct)
    {
        if (_accountsLoaded || !_canRefund || (CurrentRefund ?? 0) <= 0 || _document is { Status: not 0 }) return;
        var accounts = await PurchaseUi.LookupAsync<CatalogItem>(_session, "cash-accounts", ct);
        ct.ThrowIfCancellationRequested();
        PurchaseUi.Bind(_cash, accounts.Where(item => item.IsActive).Select(item => new PurchaseChoice(item.Id,
            $"{item.Name} · {(item.Method == 1 ? "Tiền mặt" : "Chuyển khoản")}")), nameof(PurchaseChoice.Caption));
        _accountsLoaded = true;
    }

    private string? PermissionNotice() => !_canRefund && (CurrentRefund ?? 0) > 0
        ? $"Cần người có quyền {(_kind == "sale" ? "chi tiền" : "thu tiền")} để ghi sổ phiếu có tiền hoàn. Có thể lưu nháp."
        : null;

    private string RecoveryMessage() => IsPending
        ? _recovery.Pending?.CheckedDraft == true ? "Đã tra cứu đúng phiếu. Có thể thử lại với dữ liệu và mã giao dịch đã giữ."
            : "Chưa xác định kết quả ghi sổ. Tra cứu đúng phiếu trước khi thử lại."
        : _document is { Status: not 0 } ? "Phiếu đã ghi nhận. Chỉ đọc."
        : PermissionNotice() ?? "Nhập lượng theo đơn vị gốc và xem trước giá trị từ máy chủ.";
}
