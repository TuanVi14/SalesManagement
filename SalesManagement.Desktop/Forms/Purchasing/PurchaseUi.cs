using System.Globalization;
using System.Net;
using SalesManagement.Contracts.Common;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Purchasing;

internal static class PurchaseUi
{
    internal static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    internal static string Amount(decimal value) => value.ToString("#,0.######", Vietnamese);
    internal static string Entry(decimal value) => value.ToString("0.######", Vietnamese);
    internal static string Status(short status) => status switch
    {
        0 => "Nháp", 1 => "Đã ghi sổ", 2 => "Đã hủy", 3 => "Đã đảo", _ => "Chưa xác định"
    };
    internal static Button Button(string name, string caption) => new() { Name = name, Text = caption, AutoSize = true };
    internal static Label Label(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
    internal static void Bind<T>(ComboBox combo, IEnumerable<T> items, string displayMember)
    {
        combo.DisplayMember = displayMember;
        combo.DataSource = items.ToArray();
        combo.SelectedIndex = -1;
    }

    internal static async Task<List<T>> LookupAsync<T>(SessionManager session, string route, CancellationToken ct)
    {
        var results = new List<T>();
        for (var page = 1; ; page++)
        {
            var data = await RequestAsync<PagedResult<T>>(session, HttpMethod.Get,
                FormattableString.Invariant($"{route}{(route.Contains('?') ? '&' : '?')}page={page}&pageSize=200&sort=name&isActive=true"), null, ct);
            results.AddRange(data.Items);
            if (results.Count >= data.TotalCount || data.Items.Count == 0) return results;
        }
    }

    internal static async Task<T> RequestAsync<T>(SessionManager session, HttpMethod method, string path, object? body,
        CancellationToken ct, Guid? key = null) where T : class =>
        await session.SendCatalogAsync<T>(method, path, body, ct, key,
            timeoutOverride: method == HttpMethod.Get ? null : TimeSpan.FromSeconds(90))
        ?? throw new InvalidDataException("Missing purchase response.");

    internal static bool IsUnconfirmed(Exception exception) =>
        exception is OperationCanceledException or InvalidDataException or System.Text.Json.JsonException
            or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError }
            or CatalogProblemException { Code: "operation_concurrent" or "stale_row_version" or "purchase_document_not_draft" };

    internal static string Failure(Exception exception) => exception switch
    {
        CatalogProblemException { Code: { } code } problem => code switch
        {
            "stale_row_version" => "Hóa đơn đã thay đổi. Tải lại trước khi tiếp tục.",
            "purchase_cash_insufficient" => "Quỹ không đủ số dư để thanh toán.",
            "invalid_purchase_supplier" => "Nhà cung cấp không còn hợp lệ.",
            "invalid_purchase_product" => "Hàng đã ngừng sử dụng hoặc không còn tồn tại.",
            "invalid_purchase_warehouse" => "Kho đã ngừng sử dụng hoặc không còn tồn tại.",
            "invalid_purchase_unit" or "invalid_purchase_product_unit" => "Đơn vị không còn hợp lệ cho hàng hóa.",
            "invalid_purchase_cash_account" => "Quỹ thanh toán đã ngừng sử dụng hoặc không còn tồn tại.",
            "purchase_payment_exceeds_total" => "Tiền thanh toán vượt tổng hóa đơn.",
            "invalid_purchase_discount" or "invalid_purchase_discount_percent" => "Chiết khấu không hợp lệ.",
            "invalid_business_date" or "purchase_cash_business_date_conflict" or "purchase_stock_business_date_conflict" =>
                "Kiểm tra ngày chứng từ và phát sinh đã ghi sổ.",
            _ when problem.Fields.Count > 0 => $"{problem.DisplayMessage} Trường cần kiểm tra: {string.Join(", ", problem.Fields)}.",
            _ => problem.DisplayMessage
        },
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "Không tìm thấy hóa đơn mua.",
        _ => ApiFailure.GetMessage(exception)
    };
}

internal sealed class PurchasePostRecovery
{
    internal long? DocumentId { get; set; }
    internal bool NewDraftUnconfirmed { get; set; }
    internal static Guid KeyFor(long id) => new(unchecked((int)id), unchecked((short)(id >> 32)),
        unchecked((short)(id >> 48)), 0x53, 0x4d, 0x50, 0x55, 0x52, 0x43, 0x48, 0x08);
}

internal sealed record PurchaseChoice(long Id, string Caption, decimal Factor = 1m, bool Available = true);
