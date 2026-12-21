using System.Net;
using System.Text.Json;

namespace SalesManagement.Desktop.Services.ApiClient;

public class SessionExpiredException : Exception;

internal sealed class UnconfirmedRefreshException(Exception cause) : SessionExpiredException
{
    public Exception Cause { get; } = cause;
}

internal sealed class UnconfirmedPasswordChangeException(Exception cause) : SessionExpiredException
{
    public Exception Cause { get; } = cause;
}

public sealed class InvalidCurrentPasswordException : Exception;

public static class ApiFailure
{
    public static string GetMessage(Exception exception) => exception switch
    {
        UnconfirmedRefreshException refresh =>
            $"{GetMessage(refresh.Cause)} Không thể xác nhận làm mới phiên. Vui lòng đăng nhập lại.",
        UnconfirmedPasswordChangeException change =>
            $"{GetMessage(change.Cause)} Chưa xác định kết quả đổi mật khẩu. Vui lòng đăng nhập lại.",
        SessionExpiredException => "Phiên đăng nhập đã hết hiệu lực. Vui lòng đăng nhập lại.",
        InvalidCurrentPasswordException => "Mật khẩu hiện tại không đúng.",
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } =>
            "Không thể xác minh chứng chỉ HTTPS của máy chủ. Liên hệ quản trị viên.",
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
            "Không thể xác thực yêu cầu. Vui lòng kiểm tra thông tin đăng nhập.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
            "Tài khoản không được cấp quyền cho thao tác này.",
        HttpRequestException { StatusCode: HttpStatusCode.Conflict } =>
            "Không thể lưu do dữ liệu trùng, đã thay đổi hoặc đang được sử dụng. Hãy kiểm tra và tải lại danh mục.",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
            "Có quá nhiều yêu cầu. Vui lòng đợi rồi thử lại.",
        HttpRequestException { StatusCode: >= HttpStatusCode.InternalServerError } =>
            "Máy chủ đang gặp sự cố. Vui lòng thử lại sau.",
        HttpRequestException { StatusCode: HttpStatusCode.UnprocessableEntity } =>
            "Máy chủ từ chối dữ liệu. Kiểm tra yêu cầu rồi thử lại.",
        HttpRequestException { StatusCode: not null } => "Máy chủ chưa chấp nhận yêu cầu.",
        HttpRequestException => "Không thể kết nối đến máy chủ. Kiểm tra mạng LAN và địa chỉ HTTPS.",
        OperationCanceledException => "Máy chủ phản hồi quá chậm. Vui lòng thử lại.",
        JsonException or NotSupportedException or InvalidDataException => "Phản hồi của máy chủ không hợp lệ.",
        _ => "Không thể hoàn tất yêu cầu."
    };

    internal static bool IsExpected(Exception exception) =>
        exception is SessionExpiredException or InvalidCurrentPasswordException or HttpRequestException
            or OperationCanceledException or JsonException or NotSupportedException or InvalidDataException;
}
