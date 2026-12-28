using System.Net;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Forms.Returning;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed partial class PaymentEditor
{
    private Task InitializeAsync() => _initialized ? Task.CompletedTask : RunAsync(async ct =>
    {
        if (_document is not { Status: not 0 })
        {
            await ReadPartnerChoicesAsync(ct);
            var accounts = await PurchaseUi.LookupAsync<CatalogItem>(_session, "cash-accounts", ct);
            _accounts = accounts.Select(account => new PurchaseChoice(account.Id, $"{account.Code} · {account.Name}")).ToList();
        }
        if (_document is { } document)
        {
            if (HasOwnPending)
                await ReadAndApplyDocumentAsync(document.Id, ct);
            else
                await ShowDocumentAsync(document, ct);
        }
        else
        {
            _applying = true;
            BindChoices(_cash, _accounts, null, "Quỹ");
            _applying = false;
            _notice.Text = "Chọn quỹ và nhập số tiền để lưu nháp.";
        }
        _initialized = true;
    });

    private void ApplyDocument(PaymentResponse? document, IReadOnlyList<OpenDebtResponse> debts)
    {
        _applying = true;
        _document = document;
        _dirty = false;
        _mustLookup = false;
        _retryChecked = false;
        _observedCash = null;
        _cashBalance.Text = "";
        _number.Text = document?.Number ?? (document is { } saved ? $"Nháp #{saved.Id}" : "");
        if (document is not null)
        {
            _purposeValue = document.Purpose;
            _partnerValue = document.PartnerId;
            _purpose.SelectedValue = document.Purpose;
            _date.Value = document.BusinessDate.ToDateTime(TimeOnly.MinValue);
            _amount.Text = PurchaseUi.Amount(document.Amount);
            _note.Text = document.Note ?? "";
            BindChoices(_partner, _partners, document.PartnerId, "Đối tác", !IsDebt);
            BindChoices(_cash, _accounts, document.CashAccountId, "Quỹ");
        }
        RenderDebts(debts, document?.Allocations ?? [], document is { Status: not 0 });
        _applying = false;
        ApplyToolTips();
        UpdateAmounts();
        UpdateActions();
    }

    private Task SaveAsync()
    {
        if (!_save.Enabled || !TryReadDraft(out var request)) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var id = _document?.Id;
            var debts = _openDebts;
            if (request.Purpose is 1 or 2 && request.PartnerId is { } partner)
            {
                debts = await ReadOpenDebtsAsync(partner, request.Purpose, ct);
                RenderDebts(debts, request.Allocations ?? [], false);
                if (!FitsOutstanding(debts, request.Allocations ?? []))
                {
                    _notice.Text = "Dư nợ đã thay đổi. Kiểm tra lại từng khoản phân bổ.";
                    return;
                }
            }
            PaymentResponse saved;
            try
            {
                saved = await RequestAsync<PaymentResponse>(id is null ? HttpMethod.Post : HttpMethod.Patch,
                    id is null ? "payments" : FormattableString.Invariant($"payments/{id}"), request, ct);
                VerifyDocument(saved, id);
                if (saved.Status != 0 || saved.Purpose != request.Purpose)
                    throw new InvalidDataException("Unexpected payment draft response.");
            }
            catch (Exception failure) when (ReturnUi.IsUnknown(failure))
            {
                if (id is null) _recovery.NewDraftUnconfirmed = true;
                else _mustLookup = true;
                _notice.Text = id is null ? "Chưa xác định kết quả lập nháp. Đóng phiếu và đối chiếu danh sách."
                    : "Chưa xác định kết quả lưu nháp. Tra cứu đúng phiếu trước khi tiếp tục.";
                return;
            }
            catch (CatalogProblemException failure) when (NeedsReload(failure))
            {
                _mustLookup = true;
                throw;
            }
            ApplyDocument(saved, debts);
            _notice.Text = $"Đã lưu nháp #{saved.Id}.";
        });
    }

    private bool TryReadDraft(out PaymentDraftRequest request)
    {
        request = null!;
        if (!TryMoney(_amount.Text, out var amount) || amount <= 0)
            return Reject("Nhập số tiền VND nguyên đồng lớn hơn 0.", _amount);
        if (_cash.SelectedItem is not PurchaseChoice { Id: > 0, Available: true } cash)
            return Reject("Chọn tài khoản quỹ đang hoạt động.", _cash);
        var note = _note.Text.Trim();
        IReadOnlyList<PaymentAllocationRequest> allocations = [];
        if (IsDebt)
        {
            if (_partner.SelectedItem is not PurchaseChoice { Id: > 0, Available: true })
                return Reject("Chọn đối tác để phân bổ công nợ.", _partner);
            if (!TryReadAllocations(out allocations)) return false;
            if (allocations.Count is 0 or > 200 || allocations.Sum(item => item.Amount) != amount)
                return Reject("Tổng phân bổ phải bằng số tiền phiếu.", _debts);
        }
        else if (note.Length == 0)
            return Reject("Nhập diễn giải cho phiếu thu hoặc chi khác.", _note);
        request = new(_purposeValue, _partnerValue, cash.Id, BusinessDate, amount,
            note.Length == 0 ? null : note, allocations, _document?.RowVersion);
        return true;
    }

    private bool Reject(string message, Control focus)
    {
        _notice.Text = message;
        focus.Focus();
        return false;
    }

    private Task ReloadAsync()
    {
        if (!_reload.Enabled || _document is not { } document) return Task.CompletedTask;
        if (_dirty && !_mustLookup && !_confirm("Tra cứu sẽ bỏ các thay đổi chưa lưu. Tiếp tục?")) return Task.CompletedTask;
        return RunAsync(ct => ReadAndApplyDocumentAsync(document.Id, ct));
    }

    private async Task ReadAndApplyDocumentAsync(long id, CancellationToken ct)
    {
        _retryChecked = false;
        var loaded = await ReadDocumentAsync(id, ct);
        if (_recovery.Pending is not { } pending || pending.Id != id)
        {
            await ShowDocumentAsync(loaded, ct);
            return;
        }
        if (loaded.Status != 0 || !loaded.RowVersion.AsSpan().SequenceEqual(pending.Request.ExpectedVersion))
        {
            await ShowDocumentAsync(loaded, ct);
            _recovery.Pending = null;
            if (loaded.Status == 0) _notice.Text = "Phiên bản nháp đã thay đổi. Kiểm tra và xác nhận lại trước khi ghi sổ.";
            return;
        }
        var review = await ReadReviewAsync(loaded, ct);
        ApplyDocument(loaded, review.Debts);
        ShowCashBalance(loaded.CashAccountId, review.Snapshot.CashBalance);
        if (pending.KeyConflict)
        {
            _recovery.Pending = null;
            _notice.Text = "Đã tra cứu đúng nháp. Kiểm tra dữ liệu và xác nhận ghi sổ lại.";
            return;
        }
        if (!pending.Review.Matches(review.Snapshot))
        {
            _recovery.Pending = null;
            _notice.Text = "Dữ liệu công nợ hoặc quỹ đã thay đổi. Kiểm tra và xác nhận lại trước khi ghi sổ.";
            return;
        }
        _retryChecked = true;
        _notice.Text = $"Phiếu #{id} vẫn là nháp. Có thể thử lại với nội dung đã xác nhận.";
    }

    private async Task ShowDocumentAsync(PaymentResponse document, CancellationToken ct)
    {
        var debts = document is { Status: 0, Purpose: 1 or 2, PartnerId: { } partner }
            ? await ReadOpenDebtsAsync(partner, document.Purpose, ct) : [];
        ApplyDocument(document, debts);
        _notice.Text = document.Status == 0 ? $"Đã tải nháp #{document.Id}." : "Phiếu chỉ đọc.";
    }

    private Task PostAsync()
    {
        if (!_post.Enabled || _document is not { } document) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var loaded = await ReadDocumentAsync(document.Id, ct);
            if (loaded.Status != 0 || !loaded.RowVersion.AsSpan().SequenceEqual(document.RowVersion))
            {
                await ShowDocumentAsync(loaded, ct);
                _notice.Text = "Phiếu đã thay đổi. Kiểm tra dữ liệu trước khi xác nhận lại.";
                return;
            }
            var review = await ReadReviewAsync(loaded, ct);
            var previouslyObserved = BuildReview(_openDebts, loaded.Allocations, _observedCash?.Balance);
            RenderDebts(review.Debts, loaded.Allocations, false);
            var cashChanged = _observedCash is { } cash && cash.AccountId == loaded.CashAccountId
                && cash.Balance != review.Snapshot.CashBalance;
            ShowCashBalance(loaded.CashAccountId, review.Snapshot.CashBalance);
            if (!CheckPostBalances(loaded, review)) return;
            if (cashChanged || !previouslyObserved.Outstanding.All(item => review.Snapshot.Outstanding[item.Key] == item.Value))
            {
                _notice.Text = "Dư nợ hoặc quỹ đã thay đổi. Kiểm tra dữ liệu trước khi xác nhận lại.";
                return;
            }
            var confirmation = Confirmation(loaded);
            if (!_confirm(confirmation))
            {
                _notice.Text = "Chưa ghi sổ. Phiếu vẫn là nháp.";
                return;
            }
            await SendPostAsync(new(loaded.Id, Guid.NewGuid(), new([.. loaded.RowVersion]), review.Snapshot, confirmation), ct);
        });
    }

    private Task RetryAsync()
    {
        if (!_retry.Enabled || _recovery.Pending is not { } pending) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            await ReadAndApplyDocumentAsync(pending.Id, ct);
            if (!_retryChecked || _recovery.Pending != pending) return;
            if (_confirm($"Thử lại yêu cầu ghi sổ đã giữ?{Environment.NewLine}{pending.Confirmation}"))
                await SendPostAsync(pending, ct);
            else
                _notice.Text = "Chưa gửi lại yêu cầu ghi sổ. Phiếu vẫn là nháp.";
        });
    }

    private async Task SendPostAsync(PaymentPendingPost pending, CancellationToken ct)
    {
        if (!_connected) { _notice.Text = "Mất kết nối máy chủ. Chưa gửi yêu cầu ghi sổ."; return; }
        var isRetry = _recovery.Pending == pending;
        _retryChecked = false;
        _recovery.Pending = pending;
        try
        {
            var result = await RequestAsync<PaymentResponse>(HttpMethod.Post,
                FormattableString.Invariant($"payments/{pending.Id}/post"), pending.Request, ct, pending.Key);
            VerifyDocument(result, pending.Id);
            if (result.Status != 1 || string.IsNullOrWhiteSpace(result.Number))
                throw new InvalidDataException("Unexpected payment post response.");
            _recovery.Pending = null;
            ApplyDocument(result, []);
            _notice.Text = $"Đã ghi sổ phiếu {result.Number}.";
        }
        catch (Exception failure) when (ReturnUi.IsUnknown(failure))
        {
            _notice.Text = $"Chưa xác định kết quả ghi sổ phiếu #{pending.Id}. Tra cứu đúng phiếu trước khi thử lại.";
        }
        catch (CatalogProblemException failure) when (failure.Code == "IDEMPOTENCY_MISMATCH")
        {
            _recovery.Pending = pending with { KeyConflict = true };
            _mustLookup = true;
            throw;
        }
        catch (Exception failure) when (ApiFailure.IsExpected(failure) && failure is not SessionExpiredException)
        {
            if (!isRetry || failure is not HttpRequestException { StatusCode: HttpStatusCode.Forbidden })
                _recovery.Pending = null;
            if (failure is CatalogProblemException problem && NeedsReload(problem)) _mustLookup = true;
            throw;
        }
    }

    private bool CheckPostBalances(PaymentResponse document,
        (IReadOnlyList<OpenDebtResponse> Debts, PaymentReview Snapshot) review)
    {
        if (!FitsOutstanding(review.Debts, document.Allocations))
        {
            _notice.Text = "Khoản nợ còn dư không đủ. Kiểm tra và điều chỉnh phân bổ.";
            return false;
        }
        if (document.Direction == 2 && review.Snapshot.CashBalance is { } cash && cash < document.Amount)
        {
            _notice.Text = "Quỹ không đủ số dư. Phiếu vẫn là nháp.";
            return false;
        }
        return true;
    }

    private async Task<(IReadOnlyList<OpenDebtResponse> Debts, PaymentReview Snapshot)> ReadReviewAsync(PaymentResponse document, CancellationToken ct)
    {
        var debts = document is { Purpose: 1 or 2, PartnerId: { } partner }
            ? await ReadOpenDebtsAsync(partner, document.Purpose, ct) : [];
        decimal? cash = null;
        if (_canReadCash)
        {
            var today = PaymentUi.Today;
            var report = await RequestAsync<PeriodLedger<CashLedgerLine>>(HttpMethod.Get,
                FormattableString.Invariant($"reports/cash-ledger?cashAccountId={document.CashAccountId}&fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}&page=1&pageSize=1"), null, ct);
            cash = report.Totals.Closing;
        }
        return (debts, BuildReview(debts, document.Allocations, cash));
    }

    private void ShowCashBalance(long accountId, decimal? balance)
    {
        _observedCash = balance is { } value ? (accountId, value) : null;
        _cashBalance.Text = balance is { } amount ? $"Dư quỹ hiện tại: {PaymentUi.Money(amount)}" : "";
    }

    private string Confirmation(PaymentResponse document)
    {
        var lines = new List<string>
        {
            $"Ghi sổ phiếu #{document.Id}?",
            $"Loại phiếu: {PaymentUi.PurposeCaption(document.Purpose)}",
            $"Quỹ: {_cash.Text}",
            $"Số tiền: {PaymentUi.Money(document.Amount)}"
        };
        if (document.PartnerId is not null) lines.Add($"Đối tác: {_partner.Text}");
        if (document.Purpose is 1 or 2) lines.Add($"Tổng phân bổ: {PaymentUi.Money(document.Allocations.Sum(item => item.Amount))}");
        return string.Join(Environment.NewLine, lines);
    }

    private async Task<PaymentResponse> ReadDocumentAsync(long id, CancellationToken ct)
    {
        var document = await RequestAsync<PaymentResponse>(HttpMethod.Get, FormattableString.Invariant($"payments/{id}"), null, ct);
        VerifyDocument(document, id);
        return document;
    }

    private static void VerifyDocument(PaymentResponse document, long? id)
    {
        if (document.Id <= 0 || (id is not null && id != document.Id) || document.RowVersion is not { Length: 8 })
            throw new InvalidDataException("Unexpected payment response.");
    }

    private static bool NeedsReload(CatalogProblemException failure) => failure.Code is "stale_row_version" or "payment_not_draft";

    private Task<T> RequestAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct, Guid? key = null) where T : class =>
        PurchaseUi.RequestAsync<T>(_session, method, path, body, ct, key);

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        if (_busy || !_connected || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang tải…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await work(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException failure)
        {
            if (IsDisposed) return;
            Expired = failure;
            Close();
        }
        catch (Exception failure) when (ApiFailure.IsExpected(failure))
        {
            if (!IsDisposed) _notice.Text = PaymentUi.Failure(failure);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) UpdateActions();
        }
    }
}
