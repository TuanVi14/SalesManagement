using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Payments;

internal static class PaymentUi
{
    internal static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    internal static short[] AllowedPurposes(bool isAdmin, bool receipt, bool expense) => isAdmin
        ? (receipt, expense) switch { (true, true) => [1, 2, 3, 4], (true, false) => [1, 3], (false, true) => [2, 4], _ => [] }
        : receipt ? [(short)1] : [];

    internal static string PurposeCaption(short? purpose) => purpose switch
    {
        1 => "Thu công nợ phải thu", 2 => "Chi công nợ phải trả", 3 => "Thu khác", 4 => "Chi khác",
        5 => "Thu bán hàng", 6 => "Chi mua hàng", 7 => "Chi hoàn trả bán", 8 => "Thu hoàn trả mua", _ => "Số dư đầu kỳ"
    };

    internal static string Money(decimal amount) => $"{PurchaseUi.Amount(amount)} đ";

    internal static ComboBox Choice(string name, string caption, int width) => new()
    {
        Name = name, AccessibleName = caption, Width = width, DropDownStyle = ComboBoxStyle.DropDownList
    };

    internal static NumericUpDown IdFilter(string name, string caption) => new()
    {
        Name = name, AccessibleName = caption, Maximum = long.MaxValue, Width = 100
    };

    internal static string Failure(Exception exception) => exception is CatalogProblemException problem ? problem.Code switch
    {
        "stale_row_version" or "payment_not_draft" => "Phiếu đã thay đổi. Tra cứu lại trước khi tiếp tục.",
        "payment_allocation_exceeds_outstanding" or "payment_amount_exceeds_outstanding" => "Khoản nợ còn dư không đủ. Tải lại và kiểm tra phân bổ.",
        "payment_cash_insufficient" => "Quỹ không đủ số dư. Phiếu vẫn là nháp.",
        "payment_allocations_total_mismatch" => "Tổng phân bổ phải bằng số tiền phiếu.",
        "payment_note_required" => "Nhập diễn giải cho phiếu thu hoặc chi khác.",
        "payment_purpose_forbidden" or "payment_allocation_forbidden" => "Tài khoản không có quyền thực hiện nghiệp vụ này.",
        "payment_debt_business_date_conflict" or "payment_cash_business_date_conflict" => "Ngày phiếu không phù hợp với phát sinh đã ghi sổ.",
        "IDEMPOTENCY_MISMATCH" => "Mã ghi sổ đã được dùng cho yêu cầu khác. Tra cứu lại phiếu.",
        _ => problem.DisplayMessage
    } : ApiFailure.GetMessage(exception);
}
