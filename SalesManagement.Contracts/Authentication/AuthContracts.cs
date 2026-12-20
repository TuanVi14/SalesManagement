using System.ComponentModel.DataAnnotations;

namespace SalesManagement.Contracts.Authentication;

public sealed record LoginRequest(
    [Required, StringLength(100)] string Username,
    [Required, StringLength(256)] string Password)
{
    public override string ToString() => nameof(LoginRequest);
}

public sealed record RefreshRequest(
    [Required, StringLength(43, MinimumLength = 43)] string RefreshToken)
{
    public override string ToString() => nameof(RefreshRequest);
}

public sealed record ChangePasswordRequest(
    [Required, StringLength(256)] string CurrentPassword,
    [Required, StringLength(256, MinimumLength = 12)] string NewPassword)
{
    public override string ToString() => nameof(ChangePasswordRequest);
}

public sealed record SessionResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    bool MustChangePassword)
{
    public override string ToString() => nameof(SessionResponse);
}

public sealed record SessionProfileResponse(
    string Username,
    string DisplayName,
    string StoreName,
    IReadOnlyList<string> RoleCodes,
    IReadOnlyList<string> PermissionCodes);
