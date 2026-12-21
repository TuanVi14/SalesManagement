using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SalesManagement.Desktop.Services.ApiClient;

internal sealed class CatalogProblemException(HttpStatusCode status, string? code, IReadOnlyList<string> fields)
    : HttpRequestException("The catalog request was rejected.", null, status)
{
    internal string? Code { get; } = code;
    internal IReadOnlyList<string> Fields { get; } = fields;
    internal string DisplayMessage => Code switch
    {
        "duplicate_code" => "Mã đã được sử dụng. Nhập mã khác.",
        "duplicate_barcode" => "Barcode đã được sử dụng. Nhập barcode khác.",
        "stale_row_version" => "Mục này đã thay đổi. Tải lại danh mục để lấy dữ liệu mới.",
        "conversion_in_use" or "base_unit_in_use" or "unit_in_use" => "Đơn vị hoặc hệ số đã được sử dụng.",
        "default_warehouse_in_use" => "Hãy chọn kho mặc định khác trước khi ngừng sử dụng kho này.",
        "default_warehouse_must_be_active" => "Kho mặc định phải ở trạng thái đang sử dụng.",
        "cash_method_in_use" => "Phương thức của quỹ đã được sử dụng trong giao dịch.",
        "product_group_cycle" => "Nhóm cha đã chọn làm lặp cấu trúc nhóm hàng.",
        _ => ApiFailure.GetMessage(this)
    };

    internal static async Task<CatalogProblemException> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            try
            {
                using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(ct);
                if (problem?.RootElement is { ValueKind: JsonValueKind.Object } root)
                {
                    var code = root.TryGetProperty("code", out var tag) && tag.ValueKind == JsonValueKind.String
                        ? tag.GetString()
                        : null;
                    var fields = root.TryGetProperty("fieldErrors", out var errors) && errors.ValueKind == JsonValueKind.Object
                        ? errors.EnumerateObject().Select(field => field.Name).ToArray()
                        : [];
                    return new(response.StatusCode, code, fields);
                }
            }
            catch (JsonException)
            {
                // Use the localized status message if an intermediary returns an invalid problem body.
            }
        }

        return new(response.StatusCode, null, []);
    }
}
