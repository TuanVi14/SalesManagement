namespace SalesManagement.Infrastructure.Administration;

public sealed record ManagedUser(
    long Id, string Username, string DisplayName, bool IsActive, bool MustChangePassword,
    IReadOnlyList<string> RoleCodes);

public sealed record ManagedRole(long Id, string Code, string Name, IReadOnlyList<string> PermissionCodes);

public sealed record AdministrationPage<T>(List<T> Items, long TotalCount);

public sealed record AdministratorActor(long UserId, long SessionId, int SecurityVersion, Guid CorrelationId);

public enum AdministrationFailure
{
    InvalidInput,
    Unauthorized,
    NotFound,
    Conflict,
    Unavailable
}

public sealed class AdministrationException(AdministrationFailure failure, string code)
    : Exception(code)
{
    public AdministrationFailure Failure { get; } = failure;
    public string Code { get; } = code;
}
