using System.Globalization;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using SalesManagement.Contracts.Selling;
using SalesManagement.Desktop.Forms.Catalog;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Selling;

internal sealed partial class SaleEditor
{
    private async Task SaveAsync()
    {
        if (!_save.Enabled || !TryBuild(out var request)) return;
        var id = _document?.Id;
        await RunAsync(async ct =>
        {
            var saved = await RequestAsync<SaleDocumentResponse>(id is null ? HttpMethod.Post : HttpMethod.Patch,
                id is null ? Route : $"{Route}/{id}", request, ct);
            ct.ThrowIfCancellationRequested();
            ApplyDocument(saved);
            _notice.Text = $"Đã lưu nháp #{saved.Id}. Kiểm tra số tiền server tính trước khi ghi sổ.";
        }, () =>
        {
            _draftUnconfirmed = true;
            if (id is null) _recovery.NewDraftUnconfirmed = true;
            _notice.Text = id is null
                ? "Chưa xác định kết quả tạo nháp. Đóng cửa sổ và kiểm tra danh sách nháp."
                : "Chưa xác định kết quả lưu. Tra cứu lại hóa đơn.";
        });
        SchedulePreview();
    }

    private async Task PostAsync()
    {
        if (!_post.Enabled || !_lines.EndEdit() || _dirty || _document is not { Status: 0 } draft) return;
        if (draft.PartnerId is null && draft.PaidAmount != draft.Total)
        {
            Reject(_paid, "Khách lẻ phải thanh toán đủ.");
            return;
        }
        var prompt = $"Ghi sổ hóa đơn #{draft.Id} với tổng {Money(draft.Total)} và thu {Money(draft.PaidAmount)}?";
        if (Confirm(prompt, "Xác nhận ghi sổ bán hàng"))
            await SendPostAsync(new(draft.Id, SalePostRecovery.KeyFor(draft.Id, draft.RowVersion), draft.RowVersion.ToArray()));
    }

    private async Task RetryAsync()
    {
        if (!_retry.Enabled || _recovery.Pending is not { CheckedDraft: true } pending) return;
        if (Confirm($"Gửi lại yêu cầu ghi sổ hóa đơn #{pending.DocumentId} bằng mã giao dịch đã giữ?",
                "Xác nhận ghi sổ bán hàng"))
            await SendPostAsync(pending);
    }

    private async Task SendPostAsync(SalePendingPost pending)
    {
        await RunAsync(async ct =>
        {
            var wasPending = IsPending;
            pending.CheckedDraft = false;
            _recovery.Pending = pending;
            SaleDocumentResponse posted;
            try
            {
                posted = await RequestAsync<SaleDocumentResponse>(HttpMethod.Post, $"{Route}/{pending.DocumentId}/post",
                    new PostSaleRequest(pending.Version), ct, pending.Key);
                if (posted.Id != pending.DocumentId || posted.Status != 1)
                    throw new InvalidDataException("Invalid posted document response.");
            }
            catch (Exception exception) when (ApiFailure.IsExpected(exception) && !IsUnknown(exception))
            {
                // A failed retry with revoked permissions says nothing about the first request.
                if (!wasPending || exception is not (SessionExpiredException or
                    HttpRequestException { StatusCode: HttpStatusCode.Forbidden }))
                    _recovery.Pending = null;
                throw;
            }
            ct.ThrowIfCancellationRequested();
            _recovery.Pending = null;
            ApplyDocument(posted);
            _notice.Text = $"Đã ghi sổ hóa đơn {posted.Number}.";
        }, () => _notice.Text = $"Chưa xác định kết quả ghi sổ #{pending.DocumentId}. Tra cứu trước khi thử lại.");
        SchedulePreview();
    }

    private async Task ReloadAsync()
    {
        if (!_reload.Enabled || _document is null) return;
        if (_dirty && !_draftUnconfirmed && !Confirm("Tải lại và bỏ các thay đổi chưa lưu?", Text)) return;
        await RunAsync(async ct =>
        {
            var current = await RequestAsync<SaleDocumentResponse>(HttpMethod.Get, $"{Route}/{_document.Id}", null, ct);
            if (_loaded) await LoadDocumentProductsAsync(current, ct);
            ct.ThrowIfCancellationRequested();
            _draftUnconfirmed = false;
            _mustReload = false;
            ObserveLookup(current);
            ApplyDocument(current);
            _notice.Text = IsPending ? "Hóa đơn vẫn là nháp. Có thể thử lại với mã giao dịch đã giữ."
                : current.Status == 1 ? $"Hóa đơn {current.Number} đã ghi sổ."
                : $"Hóa đơn #{current.Id} đang ở trạng thái {PurchaseUi.Status(current.Status)}.";
        });
        SchedulePreview();
    }

    private void ObserveLookup(SaleDocumentResponse? document)
    {
        if (document is null || _recovery.Pending is not { } pending || document.Id != pending.DocumentId) return;
        if (document.Status != 0 || !document.RowVersion.SequenceEqual(pending.Version)) _recovery.Pending = null;
        else pending.CheckedDraft = true;
    }

    private bool TryBuild(out SaleDraftRequest? request)
    {
        request = null;
        _errors.Clear();
        _lines.ClearFieldErrors();
        var partner = Selected(_customer) is > 0 and { } id ? id : (long?)null;
        var date = DateOnly.FromDateTime(_date.Value);
        var due = _due.Checked ? (DateOnly?)DateOnly.FromDateTime(_due.Value) : null;
        if (due < date) return Reject(_due, "Hạn nợ không được trước ngày bán.");
        if (!TryDiscount(out var amount, out var percent))
            return Reject(_discount, "Kiểm tra chiết khấu. Tỷ lệ từ 0 đến 100, số tiền là đồng nguyên.");
        if (!TryVnd(_paid.Text, out var paid)) return Reject(_paid, "Nhập số tiền thanh toán bằng đồng nguyên không âm.");
        if (!_lines.TryRead(out var rows, out var error)) return Reject(_lines, error!);
        if (_lines.PreviewSubtotal() is not { } subtotal || subtotal > MaxVnd)
            return Reject(_lines, "Tổng số tiền vượt giới hạn.");
        var discount = Discount(subtotal, amount, percent);
        if (discount > subtotal) return Reject(_discount, "Chiết khấu vượt tổng tiền hàng.");
        var total = subtotal - discount;
        if (paid > total) return Reject(_paid, "Tiền thanh toán vượt tổng hóa đơn.");
        if (partner is null && paid != total) return Reject(_paid, "Khách lẻ phải thanh toán đủ.");
        var cash = paid == 0 ? null : Selected(_cash);
        if (paid > 0 && cash is null or 0) return Reject(_cash, "Chọn quỹ nhận tiền.");
        request = new(partner, date, due, string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim(),
            amount, percent, paid, cash, rows, _document?.RowVersion, "sale");
        return true;
    }

    private bool TryDiscount(out decimal? amount, out decimal? percent)
    {
        amount = percent = null;
        if (_discountType.SelectedIndex == 0) return true;
        if (_discountType.SelectedIndex == 1 && TryVnd(_discount.Text, out var value)) { amount = value; return true; }
        if (_discountType.SelectedIndex == 2 && CatalogPages.TryAmount(_discount.Text, out value) && value <= 100)
        { percent = value; return true; }
        return false;
    }

    private static bool TryVnd(string input, out decimal value) =>
        decimal.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= MaxVnd;

    private static decimal Discount(decimal subtotal, decimal? amount, decimal? percent) =>
        amount ?? RoundToVnd((BigInteger)subtotal * (BigInteger)((percent ?? 0m) * 1_000_000m), 100_000_000);

    internal static decimal RoundToVnd(BigInteger numerator, BigInteger denominator)
    {
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        return (decimal)(remainder * 2 >= denominator ? quotient + 1 : quotient);
    }

    private bool Reject(Control control, string message)
    {
        _errors.SetError(control, message);
        _notice.Text = message;
        control.Focus();
        return false;
    }

    private void MarkEdited()
    {
        if (_applying) return;
        _dirty = true;
        _lines.ClearOfficialLineAmounts();
        UpdateTotals();
        UpdateActions();
    }

    private void UpdateTotals()
    {
        if (!_dirty && _document is { } document)
        {
            _summary.Text = Totals("Server", document.Subtotal, document.DiscountAmount, document.Total, document.PaidAmount,
                document.OutstandingAmount);
            if (document.PaymentNumber is { } payment) _summary.Text += $" · Phiếu thu {payment}";
            _summary.Text += DebtSummary(document.OutstandingAmount);
            return;
        }
        if (_lines.PreviewSubtotal() is not { } subtotal || subtotal > MaxVnd ||
            !TryDiscount(out var amount, out var percent) || !TryVnd(_paid.Text, out var paid))
        {
            _summary.Text = "Dự kiến · Kiểm tra số lượng, đơn giá, chiết khấu và thanh toán.";
            return;
        }
        var discount = Discount(subtotal, amount, percent);
        var total = subtotal - discount;
        if (discount > subtotal || paid > total)
        {
            _summary.Text = "Dự kiến · Chiết khấu vượt tiền hàng hoặc thanh toán vượt tổng hóa đơn.";
            return;
        }
        _summary.Text = Totals("Dự kiến", subtotal, discount, total, paid, total - paid) + DebtSummary(total - paid);
    }

    private string DebtSummary(decimal invoiceDebt)
    {
        if (Selected(_customer) is null or 0) return "";
        if (_document is { Status: not 0 }) return "\nNợ cũ và nợ dự kiến trước ghi sổ: không có snapshot.";
        if (_debt is null) return "\nNợ cũ và nợ dự kiến: chưa có số liệu.";
        var asOf = _debt.AsOfUtc.ToOffset(TimeSpan.FromHours(7));
        return $"\nNợ cũ đọc từ server lúc {asOf:dd/MM/yyyy HH:mm:ss}: {Money(_debt.OutstandingAmount)}"
            + $" · Nợ dự kiến: {Money(_debt.OutstandingAmount + invoiceDebt)}";
    }

    private static string Totals(string label, decimal subtotal, decimal discount, decimal total, decimal paid, decimal debt) =>
        $"{label} · Tiền hàng {Money(subtotal)} · CK {Money(discount)} · Tổng {Money(total)}"
        + $" · Thu {Money(paid)} · Nợ phát sinh {Money(debt)}";

    private static string Money(decimal amount) => $"{PurchaseUi.Amount(amount)} đ";

    private void SchedulePreview()
    {
        if (!CanEdit || !_connected || _lifetime.IsCancellationRequested) return;
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private async Task RefreshPreviewAsync(bool force)
    {
        if (!CanEdit || !_connected || _lifetime.IsCancellationRequested) return;
        if (_busy || _readingPreview) { SchedulePreview(); return; }
        var keys = _lines.StockKeys().ToArray();
        if (force) { _stock.Clear(); _debt = null; }
        var missing = keys.Where(key => !_stock.ContainsKey(key)).ToArray();
        var customerId = Selected(_customer);
        var readDebt = customerId is > 0 && _debt?.PartnerId != customerId;
        if (!readDebt && missing.Length == 0) return;
        _readingPreview = true;
        _stockRefresh.Enabled = false;
        var ct = _lifetime.Token;
        var revision = _previewRevision;
        try
        {
            if (readDebt)
            {
                try
                {
                    var debt = await RequestAsync<SaleCustomerDebtResponse>(HttpMethod.Get,
                        FormattableString.Invariant($"{Route}/sale-customer-debt?partnerId={customerId}"), null, ct);
                    if (!ct.IsCancellationRequested && _connected && revision == _previewRevision &&
                        Selected(_customer) == debt.PartnerId) _debt = debt;
                }
                catch (Exception exception) when (ApiFailure.IsExpected(exception) &&
                    exception is not (SessionExpiredException or OperationCanceledException))
                {
                    if (!ct.IsCancellationRequested && Selected(_customer) == customerId)
                        _notice.Text = $"Chưa đọc được nợ cũ. {ApiFailure.GetMessage(exception)}";
                }
            }
            foreach (var key in missing)
            {
                if (ct.IsCancellationRequested || !_connected || !CanEdit || _busy || revision != _previewRevision) break;
                try
                {
                    var stock = await RequestAsync<StockAvailabilityResponse>(HttpMethod.Get,
                        FormattableString.Invariant($"stock/availability?warehouseId={key.Warehouse}&productId={key.Product}"), null, ct);
                    if (!ct.IsCancellationRequested && _connected && revision == _previewRevision &&
                        (stock.WarehouseId, stock.ProductId) == key)
                        _stock[key] = stock;
                }
                catch (Exception exception) when (ApiFailure.IsExpected(exception) &&
                    exception is not (SessionExpiredException or OperationCanceledException))
                {
                    if (!ct.IsCancellationRequested) _notice.Text = $"Chưa đọc được tồn khả dụng. {ApiFailure.GetMessage(exception)}";
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException exception) { Expire(exception); }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!ct.IsCancellationRequested) _notice.Text = ApiFailure.GetMessage(exception);
        }
        finally
        {
            _readingPreview = false;
            if (!IsDisposed && !ct.IsCancellationRequested)
            {
                ShowStock();
                UpdateTotals();
                UpdateActions();
            }
        }
    }

    private void ShowStock() =>
        _stockNotice.Text = _lines.ShowAvailability(_stock)
            ? "Cảnh báo thiếu tồn theo số liệu vừa đọc. Máy chủ sẽ kiểm tra lại khi ghi sổ."
            : "";

    private async Task<T> RequestAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct, Guid? key = null)
        where T : class =>
        await _session.SendCatalogAsync<T>(method, path, body, ct, key,
            timeoutOverride: method == HttpMethod.Get ? null : TimeSpan.FromSeconds(90))
        ?? throw new InvalidDataException("Missing sale response.");

    private async Task RunAsync(Func<CancellationToken, Task> operation, Action? onUnknown = null)
    {
        if (_busy || !_connected || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang xử lý…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await operation(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException exception) { Expire(exception); }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (ct.IsCancellationRequested) return;
            if (onUnknown is not null && IsUnknown(exception)) onUnknown();
            else ShowError(exception);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed && !ct.IsCancellationRequested) UpdateActions();
        }
    }

    private void Expire(SessionExpiredException exception)
    {
        if (IsDisposed || _lifetime.IsCancellationRequested) return;
        Expired = exception;
        _dirty = _busy = false;
        DialogResult = DialogResult.Abort;
    }

    private static bool IsUnknown(Exception exception) =>
        exception is OperationCanceledException or InvalidDataException or System.Text.Json.JsonException or NotSupportedException
            or HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError }
            or CatalogProblemException { Code: "operation_concurrent" or "operation_duplicate" };

    private void ShowError(Exception exception)
    {
        var message = exception is CatalogProblemException problem ? problem.Code switch
        {
            "stale_row_version" or "sale_document_not_draft" => "Hóa đơn đã thay đổi. Tra cứu lại trước khi tiếp tục.",
            "IDEMPOTENCY_MISMATCH" => "Mã giao dịch đã được dùng cho dữ liệu khác. Tra cứu lại hóa đơn.",
            "sale_stock_insufficient" => "Tồn kho không đủ để ghi sổ. Cập nhật tồn rồi kiểm tra các dòng hàng.",
            "sale_draft_stale" or "sale_payment_draft_mismatch" => "Dữ liệu nháp hoặc danh mục đã thay đổi. Tra cứu và lưu lại nháp.",
            "invalid_sale_customer" => "Khách hàng đã ngừng sử dụng hoặc không còn hợp lệ.",
            "invalid_sale_cash_account" or "cash_account_requires_payment" => "Kiểm tra quỹ nhận tiền.",
            "retail_sale_payment_required" => "Khách lẻ phải thanh toán đủ.",
            "sale_payment_exceeds_total" => "Tiền thanh toán vượt tổng hóa đơn.",
            "invalid_sale_discount" or "invalid_sale_discount_percent" => "Chiết khấu không hợp lệ.",
            "sale_due_date_before_business_date" => "Hạn nợ không được trước ngày bán.",
            "invalid_sale_product" => "Hàng đã ngừng sử dụng hoặc không còn hợp lệ.",
            "invalid_sale_unit" or "invalid_sale_product_unit" => "Đơn vị không còn hợp lệ cho mặt hàng.",
            "invalid_sale_warehouse" => "Kho đã ngừng sử dụng hoặc không còn hợp lệ.",
            "invalid_sale_quantity" => "Số lượng hoặc số lượng quy đổi không hợp lệ.",
            "sale_future_business_date" => "Ngày bán không được sau ngày hiện tại khi ghi sổ.",
            "sale_stock_business_date_conflict" or "sale_cash_business_date_conflict" or "sale_debt_business_date_conflict" =>
                "Ngày bán xung đột với phát sinh đã ghi sổ.",
            _ => problem.DisplayMessage
        } : ApiFailure.GetMessage(exception);
        _notice.Text = message;
        if (exception is not CatalogProblemException rejection) return;
        if (rejection.Code is "stale_row_version" or "sale_document_not_draft" or "IDEMPOTENCY_MISMATCH") _mustReload = true;
        if (rejection.Code == "sale_stock_insufficient") _stock.Clear();
        if (rejection.StatusCode != HttpStatusCode.UnprocessableEntity) return;
        Control? first = null;
        foreach (var field in rejection.Fields)
        {
            if (field.StartsWith("lines[", StringComparison.OrdinalIgnoreCase) &&
                field.IndexOf(']') is var close && close > 6 && int.TryParse(field.AsSpan(6, close - 6), out var index))
            {
                _lines.ShowFieldError(index, close + 2 < field.Length ? field[(close + 2)..] : null, message);
                first ??= _lines;
                continue;
            }
            var control = field.ToLowerInvariant() switch
            {
                "partnerid" => (Control)_customer, "businessdate" => _date, "duedate" => _due, "note" => _note,
                "discountamount" or "discountpercent" => _discount, "paidamount" => _paid, "cashaccountid" => _cash,
                "warehouseid" => _warehouse, "lines" => _lines, "expectedversion" => _reload, _ => null
            };
            if (control is null) continue;
            _errors.SetError(control, message);
            first ??= control;
        }
        if (first is not null)
            BeginInvoke(() => { if (!IsDisposed) first.Focus(); });
    }
}

internal sealed class SalePostRecovery
{
    internal SalePendingPost? Pending { get; set; }
    internal long? DocumentId => Pending?.DocumentId;
    internal bool NewDraftUnconfirmed { get; set; }

    // A manually retried post for the same saved revision can reuse the key after a desktop restart.
    internal static Guid KeyFor(long id, byte[] version)
    {
        var identity = FormattableString.Invariant($"SalesManagement.SalePost:{id}:{Convert.ToHexString(version)}");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new Guid(hash.AsSpan(0, 16));
    }
}

internal sealed record SalePendingPost(long DocumentId, Guid Key, byte[] Version)
{
    internal bool CheckedDraft { get; set; }
}
