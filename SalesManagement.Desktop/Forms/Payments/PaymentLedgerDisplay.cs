using System.Net;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Forms.Returning;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed partial class PaymentLedgerPage
{
    private void RenderCash(IReadOnlyList<CashLedgerLine> items)
    {
        ResetGrid();
        ReturnUi.Column(_grid, "Date", "Ngày", 96);
        ReturnUi.Column(_grid, "Account", "Quỹ", 78);
        ReturnUi.Column(_grid, "Method", "Phương thức", 115);
        ReturnUi.Column(_grid, "Purpose", "Mục đích", 160);
        ReturnUi.Column(_grid, "Partner", "ID đối tác", 85);
        ReturnUi.Column(_grid, "Increase", "Thu (đ)", 115, numeric: true);
        ReturnUi.Column(_grid, "Decrease", "Chi (đ)", 115, numeric: true);
        ReturnUi.Column(_grid, "Note", "Diễn giải", 210);
        ReturnUi.Column(_grid, "Source", "Nguồn", 160);

        foreach (var item in items)
        {
            var source = CashSource(item);
            AddMovement(source, item.BusinessDate.ToString("dd/MM/yyyy"), item.CashAccountId,
                item.Method == 1 ? "Tiền mặt" : "Chuyển khoản", item.ReversalOfId is not null ? "Bút toán đảo"
                    : PaymentUi.PurposeCaption(item.Purpose), ReferenceId(item.PartnerId), Positive(item.AmountDelta),
                Positive(-item.AmountDelta), item.Note ?? "", source?.Caption ?? "");
        }
    }

    private void RenderDebt(IReadOnlyList<DebtLedgerLine> items)
    {
        ResetGrid();
        ReturnUi.Column(_grid, "Date", "Ngày", 96);
        ReturnUi.Column(_grid, "Partner", "ID đối tác", 90);
        ReturnUi.Column(_grid, "Debt", "ID khoản nợ", 100);
        ReturnUi.Column(_grid, "Movement", "Phát sinh", 145);
        ReturnUi.Column(_grid, "Increase", "Tăng (đ)", 120, numeric: true);
        ReturnUi.Column(_grid, "Decrease", "Giảm (đ)", 120, numeric: true);
        ReturnUi.Column(_grid, "Source", "Nguồn", 190);

        foreach (var item in items)
        {
            var source = DebtSource(item);
            var movement = item.MovementType switch
            {
                1 => "Số dư đầu kỳ", 2 => "Hóa đơn", 3 => "Thanh toán", 4 => "Trả hàng",
                _ when item.ReversalOfId is not null => "Bút toán đảo", _ => "Phát sinh"
            };
            AddMovement(source, item.BusinessDate.ToString("dd/MM/yyyy"), item.PartnerId, item.DebtItemId,
                movement, Positive(item.AmountDelta), Positive(-item.AmountDelta), source?.Caption ?? "");
        }
    }

    private void RenderSummary(IReadOnlyList<DebtSummaryLine> items)
    {
        ResetGrid();
        ReturnUi.Column(_grid, "Partner", "ID đối tác", 100);
        ReturnUi.Column(_grid, "Opening", "Dư đầu kỳ (đ)", 140, numeric: true);
        ReturnUi.Column(_grid, "Increase", "Tăng (đ)", 135, numeric: true);
        ReturnUi.Column(_grid, "Decrease", "Giảm (đ)", 135, numeric: true);
        ReturnUi.Column(_grid, "Closing", "Dư cuối kỳ (đ)", 140, numeric: true);

        foreach (var item in items)
            _grid.Rows[_grid.Rows.Add(item.PartnerId, PurchaseUi.Amount(item.Totals.Opening),
                PurchaseUi.Amount(item.Totals.Increase), PurchaseUi.Amount(item.Totals.Decrease),
                PurchaseUi.Amount(item.Totals.Closing))].Tag = item;
    }

    private void ResetGrid()
    {
        _grid.Rows.Clear();
        _grid.Columns.Clear();
        _reference.Text = "";
    }

    private void AddMovement(LedgerSource? source, params object[] values)
    {
        var row = _grid.Rows[_grid.Rows.Add(values)];
        row.Tag = source;
        foreach (DataGridViewCell cell in row.Cells)
            if (cell.OwningColumn?.Name is "Note" or "Source") cell.ToolTipText = cell.Value?.ToString() ?? "";
    }

    private static string ReferenceId(long? id) => id?.ToString() ?? "";

    private static string Positive(decimal amount) => amount > 0 ? PurchaseUi.Amount(amount) : "";

    private static LedgerSource? CashSource(CashLedgerLine item)
    {
        if (item.ReversalOfId is { } reversal) return ReferenceOnly("Dòng sổ gốc", reversal);
        if (item.OpeningLineId is { } opening) return ReferenceOnly("Dòng đầu kỳ", opening);
        if (item.SourceDocumentId is { } document)
        {
            return item.Purpose switch
            {
                5 => Invoice(document, sale: true),
                6 => Invoice(document, sale: false),
                7 => Return(document, sale: true),
                8 => Return(document, sale: false),
                _ => ReferenceOnly("Chứng từ nguồn", document)
            };
        }
        return item.PaymentId is { } payment && item.Purpose is >= 1 and <= 4
            ? Payment(payment, item.Purpose is 1 or 3, item.PaymentNumber)
            : null;
    }

    private static LedgerSource? DebtSource(DebtLedgerLine item)
    {
        if (item.ReversalOfId is { } reversal) return ReferenceOnly("Dòng sổ gốc", reversal);
        if (item.SourceOpeningLineId is { } opening) return ReferenceOnly("Dòng đầu kỳ", opening);
        if (item.SourcePaymentId is { } payment) return Payment(payment, item.Direction == 1);
        if (item.SourceDocumentId is not { } document) return null;
        return item.MovementType switch
        {
            2 => Invoice(document, sale: item.Direction == 1),
            4 => Return(document, sale: item.Direction == 1),
            _ => ReferenceOnly("Chứng từ nguồn", document)
        };
    }

    private static LedgerSource Invoice(long id, bool sale) => new(id,
        $"Hóa đơn {(sale ? "bán" : "mua")} #{id}", $"documents/{id}", sale ? "SalePost" : "PurchasePost");

    private static LedgerSource Return(long id, bool sale) => new(id,
        $"Trả hàng {(sale ? "bán" : "mua")} #{id}", $"documents/returns/{(sale ? "sale" : "purchase")}/{id}",
        sale ? "SaleReturnPost" : "PurchaseReturnPost");

    private static LedgerSource Payment(long id, bool receipt, string? number = null) => new(id,
        number is null ? $"Phiếu thu chi #{id}" : $"{number} · #{id}", $"payments/{id}",
        receipt ? "CashReceiptPost" : "CashExpensePost");

    private static LedgerSource ReferenceOnly(string label, long id) => new(id, $"{label} #{id}", null, null);

    private async Task ReadSourceAsync(LedgerSource source, CancellationToken ct)
    {
        if (source.Route is null || source.Permission is null)
        {
            _reference.Text = $"{source.Caption} · Chỉ có thông tin tham chiếu.";
            return;
        }
        if (!_permissions.Contains(source.Permission))
        {
            _reference.Text = $"{source.Caption} · Tài khoản không có quyền mở nguồn.";
            return;
        }

        _reference.Text = $"{source.Caption} · Đang tải…";
        try
        {
            var document = await PurchaseUi.RequestAsync<LedgerDocument>(_session, HttpMethod.Get, source.Route, null, ct);
            ct.ThrowIfCancellationRequested();
            if (document.Id != source.Id) throw new InvalidDataException("Unexpected ledger source identifier.");
            if (!Equals(_grid.CurrentRow?.Tag, source)) return;
            var total = document.Total ?? document.Amount;
            _reference.Text = $"{source.Caption} · {document.Number ?? PurchaseUi.Status(document.Status)} · "
                + $"{document.BusinessDate:dd/MM/yyyy}"
                + (total is { } amount ? $" · {PaymentUi.Money(amount)}" : "")
                + (string.IsNullOrWhiteSpace(document.Note) ? "" : $" · {document.Note}");
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            if (Equals(_grid.CurrentRow?.Tag, source))
                _reference.Text = $"{source.Caption} · Máy chủ chỉ cho phép xem tham chiếu.";
        }
        catch
        {
            if (!_disposed && Equals(_grid.CurrentRow?.Tag, source)) _reference.Text = source.Caption;
            throw;
        }
    }

    private sealed record LedgerSource(long Id, string Caption, string? Route, string? Permission);

    private sealed record LedgerDocument(long Id, string? Number, short Status, DateOnly BusinessDate,
        decimal? Amount, decimal? Total, string? Note);
}
