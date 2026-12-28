using System.Globalization;
using System.Net;
using SalesManagement.Contracts.Returning;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Returning;

internal static class ReturnUi
{
    internal static string Route(string kind) => $"documents/returns/{kind}";
    internal static string KindCaption(string kind) => kind == "sale" ? "Trả hàng bán" : "Trả hàng mua";
    internal static string CashCaption(string kind) => kind == "sale" ? "Chi hoàn" : "Nhận hoàn";
    internal static string Money(decimal amount) => $"{PurchaseUi.Amount(amount)} đ";

    internal static FlowLayoutPanel Bar(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        panel.Controls.AddRange(controls);
        return panel;
    }

    internal static DateTimePicker DateField(string name, string caption, bool filter = false) => new()
    {
        Name = name, AccessibleName = caption, Format = DateTimePickerFormat.Custom,
        CustomFormat = "dd/MM/yyyy", ShowCheckBox = filter, Checked = !filter, Width = 118
    };

    internal static DataGridView Grid(string name, string caption) => new()
    {
        Name = name, AccessibleName = caption, Dock = DockStyle.Fill, BackgroundColor = Color.White,
        RowHeadersVisible = false, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };

    internal static void Column(DataGridView grid, string name, string caption, int width, bool numeric = false)
    {
        var column = new DataGridViewTextBoxColumn
        {
            Name = name, HeaderText = caption, Width = width, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        if (numeric) column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add(column);
    }

    internal static bool TryQuantity(string text, out decimal quantity)
    {
        const NumberStyles style = NumberStyles.AllowDecimalPoint;
        var format = text.Contains(',') ? PurchaseUi.Vietnamese : CultureInfo.InvariantCulture;
        return decimal.TryParse(text, style, format, out quantity) && decimal.Round(quantity, 6) == quantity;
    }

    internal static bool IsUnknown(Exception exception) =>
        exception is OperationCanceledException or InvalidDataException or System.Text.Json.JsonException or NotSupportedException
            or HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError }
            or CatalogProblemException { Code: "operation_concurrent" or "operation_duplicate" };

    internal static string Failure(Exception exception) => exception is CatalogProblemException problem ? problem.Code switch
    {
        "stale_row_version" or "return_not_draft" => "Chứng từ đã thay đổi. Tra cứu lại trước khi thao tác.",
        "return_stock_insufficient" => "Tồn kho không đủ để trả hàng mua. Kiểm tra kho trước khi ghi sổ.",
        "return_cash_insufficient" => "Quỹ không đủ số dư để hoàn tiền. Chứng từ vẫn là nháp.",
        "return_refund_forbidden" => "Đã giữ nháp. Cần người có quyền thu hoặc chi tương ứng để ghi sổ.",
        "return_refund_confirmation_required" => "Số tiền hoàn đã thay đổi. Kiểm tra lại và xác nhận số tiền mới.",
        "return_draft_amount_changed" => "Giá trị trả đã thay đổi. Xem trước và lưu lại nháp.",
        "return_quantity_exceeds_remaining" => "Lượng trả vượt lượng còn được trả. Kiểm tra các dòng gốc đã tải lại.",
        "return_invalid_business_date" => "Ngày trả phải từ ngày hóa đơn gốc đến ngày hiện tại.",
        "return_cash_account_required" => "Chọn quỹ đang hoạt động để thu hoặc chi tiền hoàn.",
        "return_original_not_found" or "return_original_not_posted" => "Hóa đơn gốc không còn đủ điều kiện trả.",
        "IDEMPOTENCY_MISMATCH" => "Mã ghi sổ đã được dùng cho yêu cầu khác. Tra cứu chính chứng từ.",
        _ => problem.DisplayMessage
    } : ApiFailure.GetMessage(exception);
}

internal sealed class ReturnPostRecovery
{
    internal ReturnPendingPost? Pending { get; set; }
    internal bool NewDraftUnconfirmed { get; set; }
    internal bool HasUnconfirmed => Pending is not null || NewDraftUnconfirmed;

    internal bool ObserveLookup(ReturnDocumentResponse document)
    {
        if (Pending is not { } pending || pending.DocumentId != document.Id) return false;
        var changedDraft = document.Status == 0 && !document.RowVersion.AsSpan().SequenceEqual(pending.Request.ExpectedVersion);
        if (document.Status != 0 || changedDraft)
            Pending = null;
        else
            pending.CheckedDraft = true;
        return changedDraft;
    }
}

internal sealed record ReturnPendingPost(long DocumentId, Guid Key, PostReturnRequest Request)
{
    internal bool CheckedDraft { get; set; }
}
