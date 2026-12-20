using System.Diagnostics;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Authentication;

public sealed class AuthService(
    AppDbContext db,
    IPasswordHasher<User> passwords,
    UnknownUserPassword unknownUser,
    AccessTokens tokens,
    TimeProvider clock)
{
    private const int FailedLoginLimit = 5;

    public bool IsConfigured => tokens.IsConfigured;

    public async Task<SessionResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var normalized = request.Username.Trim().ToUpperInvariant();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Users
            .FromSql($"SELECT * FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE UsernameNormalized = {normalized}")
            .SingleOrDefaultAsync(ct);
        var now = GetSessionTime();
        var utc = now.UtcDateTime;

        if (user is null || !user.IsActive || user.LockoutEndUtc > utc)
        {
            unknownUser.Verify(request.Password);
            return null;
        }

        var store = await FindAuditStoreAsync(ct);
        var verification = passwords.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            user.FailedLoginCount = user.LockoutEndUtc is not null
                ? 1
                : Math.Min(user.FailedLoginCount, FailedLoginLimit - 1) + 1;
            user.LockoutEndUtc = user.FailedLoginCount >= FailedLoginLimit ? utc.AddMinutes(15) : null;
            Audit(store.Id, user.Id, "Auth.LoginFailed", utc);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return null;
        }

        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwords.HashPassword(user, request.Password);
        }

        var refresh = CreateSession(user, utc, utc.AddHours(8));
        Audit(store.Id, user.Id, "Auth.Login", utc);
        await db.SaveChangesAsync(ct);
        var response = tokens.Issue(user, refresh.Session, refresh.Secret, now);
        await transaction.CommitAsync(ct);
        return response;
    }

    public async Task<SessionResponse?> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = HashRefreshToken(request.RefreshToken);
        var existing = await db.AuthSessions.AsNoTracking()
            .SingleOrDefaultAsync(session => session.RefreshTokenHash == hash, ct);

        if (existing is null)
        {
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await GetLockedUserAsync(existing.UserId, ct);
        var now = GetSessionTime();
        var utc = now.UtcDateTime;

        if (user is null || !user.IsActive || existing.SecurityVersion != user.SecurityVersion
            || existing.ExpiresAtUtc <= utc.AddSeconds(1))
        {
            return null;
        }

        if (await RevokeSessionAsync(existing.Id, user.Id, user.SecurityVersion, utc, ct) != 1)
        {
            return null;
        }

        var refresh = CreateSession(user, utc, existing.ExpiresAtUtc);
        var store = await FindAuditStoreAsync(ct);
        Audit(store.Id, user.Id, "Auth.Refresh", utc);
        await db.SaveChangesAsync(ct);
        var response = tokens.Issue(user, refresh.Session, refresh.Secret, now);
        await transaction.CommitAsync(ct);
        return response;
    }

    public async Task<SessionProfileResponse?> GetProfileAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var store = await AdministrationStore.FindAsync(db, ct);
        if (store is null)
        {
            return null;
        }

        var userId = GetSession(principal).UserId;
        var roleCodes = await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            where assignment.UserId == userId
            orderby role.Code
            select role.Code).ToArrayAsync(ct);

        return new SessionProfileResponse(
            principal.FindFirstValue(AuthenticationSetup.UsernameClaim)!,
            principal.Identity!.Name!,
            store.Name,
            roleCodes,
            principal.FindAll(AccessTokens.PermissionClaim).Select(claim => claim.Value)
                .Order(StringComparer.Ordinal).ToArray());
    }

    public async Task<bool> LogoutAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var session = GetSession(principal);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await GetLockedUserAsync(session.UserId, ct);
        var utc = clock.GetUtcNow().UtcDateTime;

        if (user is null || !user.IsActive || user.SecurityVersion != session.Version
            || await RevokeSessionAsync(session.Id, session.UserId, session.Version, utc, ct) != 1)
        {
            return false;
        }

        var store = await FindAuditStoreAsync(ct);
        Audit(store.Id, session.UserId, "Auth.Logout", utc);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    internal async Task<PasswordChangeResult> ChangePasswordAsync(
        ClaimsPrincipal principal, ChangePasswordRequest request, CancellationToken ct)
    {
        var session = GetSession(principal);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await GetLockedUserAsync(session.UserId, ct);
        var utc = clock.GetUtcNow().UtcDateTime;
        if (user is null || !user.IsActive || user.SecurityVersion != session.Version
            || !await db.AuthSessions.AnyAsync(current => current.Id == session.Id && current.UserId == session.UserId
                && current.SecurityVersion == session.Version && current.RevokedAtUtc == null && current.ExpiresAtUtc > utc, ct))
        {
            return PasswordChangeResult.InvalidSession;
        }

        if (passwords.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            return PasswordChangeResult.IncorrectCurrentPassword;
        }

        var store = await FindAuditStoreAsync(ct);
        user.PasswordHash = passwords.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        user.UpdatedAtUtc = utc;
        user.SecurityVersion = checked(user.SecurityVersion + 1);

        await db.AuthSessions.Where(current => current.UserId == session.UserId && current.RevokedAtUtc == null)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.RevokedAtUtc, utc), ct);

        Audit(store.Id, session.UserId, "Auth.ChangePassword", utc);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return PasswordChangeResult.Success;
    }

    private Task<User?> GetLockedUserAsync(long userId, CancellationToken ct) =>
        db.Users.FromSql($"SELECT * FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE Id = {userId}")
            .SingleOrDefaultAsync(ct);

    private Task<int> RevokeSessionAsync(long sessionId, long userId, int version, DateTime utc, CancellationToken ct) =>
        db.AuthSessions.Where(current => current.Id == sessionId && current.UserId == userId
                && current.SecurityVersion == version && current.RevokedAtUtc == null && current.ExpiresAtUtc > utc)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.RevokedAtUtc, utc), ct);

    private (AuthSession Session, string Secret) CreateSession(User user, DateTime utc, DateTime expires)
    {
        var secret = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var session = new AuthSession
        {
            UserId = user.Id,
            SecurityVersion = user.SecurityVersion,
            CreatedAtUtc = utc,
            ExpiresAtUtc = expires,
            RefreshTokenHash = HashRefreshToken(secret)
        };
        db.AuthSessions.Add(session);
        return (session, secret);
    }

    private async Task<Store> FindAuditStoreAsync(CancellationToken ct) =>
        await AdministrationStore.FindAsync(db, ct)
            ?? throw new InvalidOperationException("Authentication requires a single configured store.");

    private void Audit(long storeId, long userId, string action, DateTime utc)
    {
        var correlationId = Guid.TryParseExact(Activity.Current?.TraceId.ToHexString(), "N", out var traceId)
            ? traceId
            : Guid.NewGuid();
        db.AuditLogs.Add(AdministrationAudit.Create(storeId, userId, action, "User", userId, correlationId, utc));
    }

    private static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private DateTimeOffset GetSessionTime() =>
        DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());

    private static (long UserId, long Id, int Version) GetSession(ClaimsPrincipal principal) => (
        long.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)!, CultureInfo.InvariantCulture),
        long.Parse(principal.FindFirstValue(AccessTokens.SessionClaim)!, CultureInfo.InvariantCulture),
        int.Parse(principal.FindFirstValue(AccessTokens.VersionClaim)!, CultureInfo.InvariantCulture));
}

internal enum PasswordChangeResult
{
    InvalidSession,
    IncorrectCurrentPassword,
    Success
}

public sealed class UnknownUserPassword
{
    private readonly User user = new();
    private readonly IPasswordHasher<User> passwords;
    private readonly string hash;

    public UnknownUserPassword(IPasswordHasher<User> passwords)
    {
        this.passwords = passwords;
        hash = passwords.HashPassword(user, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    }

    public void Verify(string password) => passwords.VerifyHashedPassword(user, hash, password);
}
