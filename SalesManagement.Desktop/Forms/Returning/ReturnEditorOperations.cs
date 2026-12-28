using System.Net;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Returning;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Returning;

internal sealed partial class ReturnEditor
{
    private string Route => ReturnUi.Route(_kind);

    private Task InitializeAsync() => _initialized ? Task.CompletedTask : RunAsync(async ct =>
    {
        if (_document is { Status: 0 } document)
        {
            ApplyDocument(document, await ReadOriginAsync(document.OriginalDocumentId, ct));
            await LoadCashAsync(ct);
        }
        _initialized = true;
        _notice.Text = RecoveryMessage();
    });

    private Task FindOriginsAsync() => RunAsync(async ct =>
    {
        var search = Uri.EscapeDataString(_originSearch.Text.Trim());
        var response = await SendAsync<PagedResult<ReturnOriginSummary>>(HttpMethod.Get,
            $"{Route}/originals?page=1&pageSize=50&search={search}", null, ct);
        ct.ThrowIfCancellationRequested();
        _originChoice.DataSource = response.Items.ToArray();
        _originChoice.SelectedIndex = response.Items.Count > 0 ? 0 : -1;
        _notice.Text = response.Items.Count switch
        {
            0 => "Không tìm thấy hóa đơn gốc đã ghi sổ.",
            _ when response.TotalCount > response.Items.Count => "Hiện 50 kết quả. Thu hẹp từ khóa để tìm hóa đơn khác.",
            _ => $"Có {response.Items.Count} hóa đơn phù hợp."
        };
    });

    private Task SelectOriginAsync()
    {
        if (!_selectOrigin.Enabled || _originChoice.SelectedItem is not ReturnOriginSummary choice
            || _origin?.Document.Id == choice.Id) return Task.CompletedTask;
        if (_origin is not null && ReadQuantities().Values.Any(value => value.Length > 0 && value != "0")
            && !_confirm("Đổi hóa đơn gốc sẽ bỏ số lượng đã nhập. Tiếp tục?")) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            ApplyOrigin(await ReadOriginAsync(choice.Id, ct), new Dictionary<long, string>());
            MarkEdited();
            _notice.Text = "Nhập lượng theo đơn vị gốc, sau đó xem trước giá trị từ máy chủ.";
            BeginInvoke(() => { if (!IsDisposed) FocusQuantity(); });
        });
    }

    private Task PreviewAsync()
    {
        if (!_preview.Enabled || !TryReadRequest(out var input)) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            ApplyOrigin(await ReadOriginAsync(input.OriginalDocumentId, ct), ReadQuantities());
            ApplyQuote(await ReadPreviewAsync(input, ct));
            await LoadCashAsync(ct);
            _notice.Text = PermissionNotice() ?? "Đã cập nhật giá trị và công nợ theo máy chủ.";
        });
    }

    private Task SaveAsync()
    {
        if (!_save.Enabled || !TryReadRequest(out var input)) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var id = _document?.Id;
            ReturnDocumentResponse saved;
            try
            {
                saved = await SendAsync<ReturnDocumentResponse>(id is null ? HttpMethod.Post : HttpMethod.Patch,
                    id is null ? Route : $"{Route}/{id}", input, ct);
                if (saved.Id <= 0 || saved.Status != 0 || (id is not null && saved.Id != id)
                    || saved.OriginalDocumentId != input.OriginalDocumentId || saved.RowVersion.Length != 8)
                    throw new InvalidDataException("Unexpected return draft response.");
            }
            catch (Exception failure) when (ReturnUi.IsUnknown(failure))
            {
                if (id is null) _recovery.NewDraftUnconfirmed = true;
                else _mustLookup = true;
                throw;
            }
            ApplyDocument(saved, _origin);
            _notice.Text = PermissionNotice() ?? $"Đã lưu nháp #{saved.Id}.";
        }, () => _notice.Text = _document is null
            ? "Chưa xác định kết quả lập nháp. Đóng phiếu và đối chiếu danh sách."
            : "Chưa xác định kết quả lưu nháp. Tra cứu đúng phiếu trước khi tiếp tục.");
    }

    private Task ReloadAsync()
    {
        if (!_reload.Enabled || _document is not { } document) return Task.CompletedTask;
        if (_dirty && !_confirm("Tra cứu sẽ bỏ các thay đổi chưa lưu. Tiếp tục?")) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var loaded = await ReadDocumentAsync(document.Id, ct);
            var changedRevision = _recovery.ObserveLookup(loaded);
            ApplyDocument(loaded, null);
            if (loaded.Status == 0)
            {
                ApplyOrigin(await ReadOriginAsync(loaded.OriginalDocumentId, ct), SavedQuantities(loaded));
                await LoadCashAsync(ct);
            }
            _initialized = true;
            _notice.Text = changedRevision
                ? "Phiên bản phiếu đã đổi. Kiểm tra dữ liệu và xác nhận lại trước khi ghi sổ."
                : RecoveryMessage();
        });
    }

    private Task PostAsync()
    {
        if (!_post.Enabled || _document is not { } document || !TryReadRequest(out var input)) return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            var loaded = await ReadDocumentAsync(document.Id, ct);
            if (loaded.Status != 0 || !loaded.RowVersion.AsSpan().SequenceEqual(document.RowVersion))
            {
                ApplyDocument(loaded, null);
                if (loaded.Status == 0)
                    ApplyOrigin(await ReadOriginAsync(loaded.OriginalDocumentId, ct), SavedQuantities(loaded));
                _notice.Text = "Phiếu đã thay đổi. Kiểm tra phiên bản mới trước khi ghi sổ.";
                return;
            }
            var oldOrigin = _origin;
            var previousRefund = CurrentRefund;
            var previousDebt = _quote?.DebtReduction ?? document.DebtReduction;
            var source = await ReadOriginAsync(input.OriginalDocumentId, ct);
            ApplyOrigin(source, ReadQuantities());
            var review = await ReadPreviewAsync(input, ct);
            ApplyQuote(review);
            await LoadCashAsync(ct);
            if (ChangedDraftAmounts(document, review))
            {
                _dirty = true;
                _notice.Text = "Giá trị trả đã thay đổi. Kiểm tra và lưu lại nháp trước khi ghi sổ.";
                return;
            }
            if ((oldOrigin is not null && RemainingChanged(oldOrigin, source, input.Lines))
                || previousRefund != review.RefundAmount || previousDebt != review.DebtReduction)
            {
                _notice.Text = "Lượng còn trả hoặc tiền đối trừ, hoàn đã thay đổi. Kiểm tra lại trước khi xác nhận ghi sổ.";
                return;
            }
            if (PermissionNotice() is { } missingPermission)
            {
                _notice.Text = missingPermission;
                return;
            }
            var account = _cash.SelectedItem as PurchaseChoice;
            if (review.RefundAmount > 0 && (account is null || account.Id <= 0))
            {
                _notice.Text = "Chọn tài khoản quỹ để xác nhận số tiền hoàn thực tế.";
                BeginInvoke(() => { if (!IsDisposed) _cash.Focus(); });
                return;
            }
            var settlement = review.RefundAmount > 0
                ? $"{ReturnUi.CashCaption(_kind)} thực tế {ReturnUi.Money(review.RefundAmount)} qua quỹ {account?.Caption}."
                : "Phiếu này không phát sinh tiền hoàn.";
            if (!_confirm($"Ghi sổ phiếu #{document.Id}?\nGiá trị trả {ReturnUi.Money(review.Total)}. " +
                $"Giảm nợ {ReturnUi.Money(review.DebtReduction)}.\n{settlement}"))
            {
                _notice.Text = "Chưa ghi sổ. Phiếu vẫn là nháp.";
                return;
            }
            var payload = new PostReturnRequest([.. document.RowVersion], review.RefundAmount > 0 ? account?.Id : null,
                review.RefundAmount > 0 ? review.RefundAmount : null);
            await SendPostAsync(new ReturnPendingPost(document.Id, Guid.NewGuid(), payload), ct);
        }, ShowUnconfirmedPost);
    }

    private Task RetryAsync()
    {
        if (!_retry.Enabled || _recovery.Pending is not { CheckedDraft: true } pending) return Task.CompletedTask;
        var refund = pending.Request.ConfirmedRefundAmount ?? 0;
        if (!_confirm($"Thử lại ghi sổ phiếu #{pending.DocumentId} bằng mã giao dịch đã giữ?\n" +
            $"{ReturnUi.CashCaption(_kind)} đã xác nhận: {ReturnUi.Money(refund)}."))
            return Task.CompletedTask;
        return RunAsync(ct => SendPostAsync(pending, ct), ShowUnconfirmedPost);
    }

    private async Task SendPostAsync(ReturnPendingPost pending, CancellationToken ct)
    {
        if (!_connected)
        {
            _notice.Text = "Mất kết nối máy chủ. Chưa gửi yêu cầu ghi sổ.";
            return;
        }
        var wasPending = IsPending;
        pending.CheckedDraft = false;
        _recovery.Pending = pending;
        try
        {
            var result = await SendAsync<ReturnDocumentResponse>(HttpMethod.Post, $"{Route}/{pending.DocumentId}/post",
                pending.Request, ct, pending.Key);
            if (result.Id != pending.DocumentId || result.Status != 1)
                throw new InvalidDataException("Unexpected return posting response.");
            ct.ThrowIfCancellationRequested();
            _recovery.Pending = null;
            ApplyDocument(result, null);
            _notice.Text = $"Đã ghi sổ phiếu {result.Number}.";
        }
        catch (Exception failure) when (ApiFailure.IsExpected(failure) && !ReturnUi.IsUnknown(failure))
        {
            if (failure is not SessionExpiredException && failure is not CatalogProblemException { Code: "IDEMPOTENCY_MISMATCH" }
                && (!wasPending || failure is not HttpRequestException { StatusCode: HttpStatusCode.Forbidden }))
                _recovery.Pending = null;
            if (failure is HttpRequestException { StatusCode: HttpStatusCode.Forbidden }
                && pending.Request.ConfirmedRefundAmount is > 0)
            {
                _notice.Text = $"Cần người có quyền trả hàng và quyền {(_kind == "sale" ? "chi tiền" : "thu tiền")} để ghi sổ khoản hoàn."
                    + (IsPending ? " Tra cứu đúng phiếu trước khi tiếp tục." : " Phiếu vẫn là nháp.");
                return;
            }
            throw;
        }
    }

    private void ShowUnconfirmedPost()
    {
        _notice.Text = _recovery.Pending is { } pending
            ? $"Chưa xác định kết quả ghi sổ phiếu #{pending.DocumentId}. Tra cứu đúng phiếu trước khi thử lại."
            : "Chưa đọc được dữ liệu để xác nhận. Ghi sổ chưa được gửi.";
    }

    private bool TryReadRequest(out ReturnDraftRequest input)
    {
        input = null!;
        if (_origin is null || !_grid.EndEdit()) return false;
        var selected = new List<ReturnLineRequest>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not long id) continue;
            var text = Convert.ToString(row.Cells["ReturnQuantity"].Value)?.Trim() ?? "";
            if (text.Length == 0) continue;
            if (!ReturnUi.TryQuantity(text, out var quantity))
            {
                _notice.Text = "Nhập lượng không âm, tối đa sáu chữ số thập phân.";
                _grid.CurrentCell = row.Cells["ReturnQuantity"];
                return false;
            }
            if (quantity > 0) selected.Add(new(id, quantity));
        }
        if (selected.Count is 0 or > 200)
        {
            _notice.Text = "Nhập lượng trả cho từ một đến 200 dòng gốc.";
            FocusQuantity();
            return false;
        }
        input = new(_origin.Document.Id, DateOnly.FromDateTime(_date.Value), _note.Text.Trim(), selected, _document?.RowVersion);
        return true;
    }

    private async Task<ReturnOriginResponse> ReadOriginAsync(long id, CancellationToken ct)
    {
        var source = await SendAsync<ReturnOriginResponse>(HttpMethod.Get, $"{Route}/originals/{id}", null, ct);
        return source.Document.Id == id ? source : throw new InvalidDataException("Unexpected return origin.");
    }

    private async Task<ReturnDocumentResponse> ReadDocumentAsync(long id, CancellationToken ct)
    {
        var document = await SendAsync<ReturnDocumentResponse>(HttpMethod.Get, $"{Route}/{id}", null, ct);
        return document.Id == id ? document : throw new InvalidDataException("Unexpected return document.");
    }

    private Task<ReturnPreviewResponse> ReadPreviewAsync(ReturnDraftRequest input, CancellationToken ct) =>
        SendAsync<ReturnPreviewResponse>(HttpMethod.Post, $"{Route}/preview", input, ct);

    private Task<T> SendAsync<T>(HttpMethod method, string route, object? body, CancellationToken ct, Guid? key = null)
        where T : class => PurchaseUi.RequestAsync<T>(_session, method, route, body, ct, key);

    private static bool ChangedDraftAmounts(ReturnDocumentResponse document, ReturnPreviewResponse quote) =>
        document.Total != quote.Total || document.Subtotal != quote.Subtotal || document.DiscountAmount != quote.DiscountAmount
        || !document.Lines.OrderBy(line => line.OriginalLineId).Select(line => (line.OriginalLineId, line.NetAmount))
            .SequenceEqual(quote.Lines.OrderBy(line => line.OriginalLineId).Select(line => (line.OriginalLineId, line.NetAmount)));

    private static bool RemainingChanged(ReturnOriginResponse previous, ReturnOriginResponse current,
        IReadOnlyList<ReturnLineRequest> requested)
    {
        var oldLimits = previous.Lines.ToDictionary(line => line.Id, line => line.RemainingBase);
        var newLimits = current.Lines.ToDictionary(line => line.Id, line => line.RemainingBase);
        return requested.Any(line => oldLimits.GetValueOrDefault(line.OriginalLineId) != newLimits.GetValueOrDefault(line.OriginalLineId));
    }

    private async Task RunAsync(Func<CancellationToken, Task> operation, Action? onUnknown = null)
    {
        if (_busy || !_connected || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang xử lý…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await operation(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException failure) { Expire(failure); }
        catch (Exception failure) when (ApiFailure.IsExpected(failure))
        {
            if (ct.IsCancellationRequested) return;
            if (onUnknown is not null && ReturnUi.IsUnknown(failure)) onUnknown();
            else await ShowFailureAsync(failure, ct);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed && !ct.IsCancellationRequested) UpdateActions();
        }
    }

    private async Task ShowFailureAsync(Exception failure, CancellationToken ct)
    {
        _notice.Text = ReturnUi.Failure(failure);
        if (failure is not CatalogProblemException problem) return;
        if (problem.Code is "stale_row_version" or "return_not_draft" or "IDEMPOTENCY_MISMATCH")
            _mustLookup = true;
        if (problem.Code == "return_draft_amount_changed") _dirty = true;
        if (problem.Code is not ("return_quantity_exceeds_remaining" or "return_refund_confirmation_required"
            or "return_draft_amount_changed" or "return_cash_account_required")) return;
        if (_origin is not { } source || !_connected || IsPending) return;
        try
        {
            var quantities = ReadQuantities();
            _quote = null;
            _quoteStale = true;
            ApplyOrigin(await ReadOriginAsync(source.Document.Id, ct), quantities);
            if (problem.Code != "return_quantity_exceeds_remaining" && TryReadRequest(out var request))
                ApplyQuote(await ReadPreviewAsync(request, ct));
            if (problem.Code == "return_cash_account_required") _accountsLoaded = false;
            await LoadCashAsync(ct);
        }
        catch (SessionExpiredException exception) { Expire(exception); }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!ct.IsCancellationRequested) _notice.Text += $" {ReturnUi.Failure(exception)}";
        }
    }

    private void Expire(SessionExpiredException failure)
    {
        if (IsDisposed || _lifetime.IsCancellationRequested) return;
        Expired = failure;
        _dirty = _busy = false;
        DialogResult = DialogResult.Abort;
    }
}
