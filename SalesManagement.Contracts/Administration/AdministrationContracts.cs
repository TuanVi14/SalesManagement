using System.ComponentModel.DataAnnotations;

namespace SalesManagement.Contracts.Administration;

public sealed class CreateUserRequest
{
    [Required, StringLength(100)]
    public required string Username { get; init; }

    [Required, StringLength(250)]
    public required string DisplayName { get; init; }

    [Required, StringLength(50)]
    public required string RoleCode { get; init; }

    [Required, StringLength(256, MinimumLength = 12)]
    public required string InitialPassword { get; init; }

    [StringLength(500)]
    public string? Reason { get; init; }
}

public sealed record UpdateUserRequest(
    [StringLength(250)] string? DisplayName = null,
    [StringLength(50)] string? RoleCode = null,
    bool? IsActive = null,
    [StringLength(500)] string? Reason = null);

public sealed class ResetUserPasswordRequest
{
    [Required, StringLength(256, MinimumLength = 12)]
    public required string NewPassword { get; init; }

    [StringLength(500)]
    public string? Reason { get; init; }
}

public sealed record UpdateStoreSettingsRequest(
    [StringLength(250)] string? Name = null,
    [StringLength(500)] string? Address = null,
    [StringLength(30)] string? Phone = null,
    [StringLength(500)] string? Reason = null);

public sealed record UserResponse(
    long Id, string Username, string DisplayName, bool IsActive, bool MustChangePassword,
    IReadOnlyList<string> RoleCodes);

public sealed record RoleResponse(long Id, string Code, string Name, IReadOnlyList<string> PermissionCodes);

public sealed record StoreSettingsResponse(
    long Id, string Name, string? Address, string? Phone, string Currency, string TimeZone);

public sealed record AuditLogResponse(
    long Id, long? UserId, string Action, string EntityType, long? EntityId,
    Guid CorrelationId, DateTime OccurredAtUtc, string? Reason, string? ChangeSummary);
