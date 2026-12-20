using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Infrastructure.Administration;

public sealed class AdministrationService(AppDbContext db, IPasswordHasher<User> passwordHasher, TimeProvider clock)
{
    private const string AdminRole = "Admin";
    private static readonly string[] SupportedRoles = [AdminRole, "Cashier", "Warehouse"];

    public async Task<AdministrationPage<ManagedUser>> ListUsersAsync(
        int page, int pageSize, CancellationToken cancellationToken)
    {
        var users = db.Users.AsNoTracking();
        var totalCount = await users.LongCountAsync(cancellationToken);
        var items = await ProjectUsers(users.OrderBy(user => user.Id).Skip((page - 1) * pageSize).Take(pageSize))
            .ToListAsync(cancellationToken);
        return new AdministrationPage<ManagedUser>(items, totalCount);
    }

    public async Task<ManagedUser> GetUserAsync(long id, CancellationToken cancellationToken) =>
        await ProjectUsers(db.Users.AsNoTracking().Where(user => user.Id == id))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new AdministrationException(AdministrationFailure.NotFound, "user_not_found");

    public Task<ManagedUser> CreateUserAsync(
        AdministratorActor actor, string username, string displayName, string roleCode, string password,
        string? reason, CancellationToken cancellationToken) =>
        WithAdministrationLockAsync(async () =>
        {
            await CheckActorAsync(actor, "UserAdmin", cancellationToken);
            var normalized = NormalizeUsername(username);
            if (await db.Users.AnyAsync(user => user.UsernameNormalized == normalized, cancellationToken))
            {
                throw new AdministrationException(AdministrationFailure.Conflict, "username_taken");
            }

            var role = await FindRoleAsync(roleCode, cancellationToken);
            var store = await RequireStoreAsync(cancellationToken);
            var now = clock.GetUtcNow().UtcDateTime;
            var user = CreateAccount(normalized, displayName, password);
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken);

            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            db.AuditLogs.Add(AdministrationAudit.Create(
                store.Id, actor.UserId, "UserCreated", "User", user.Id, actor.CorrelationId,
                now, AuditReason(reason), role.Code));
            await db.SaveChangesAsync(cancellationToken);
            return new ManagedUser(user.Id, normalized, user.DisplayName, true, true, [role.Code]);
        }, cancellationToken);

    public Task<ManagedUser> UpdateUserAsync(
        AdministratorActor actor, long id, string? displayName, string? roleCode, bool? isActive,
        string? reason, CancellationToken cancellationToken) =>
        WithAdministrationLockAsync(async () =>
        {
            await CheckActorAsync(actor, "UserAdmin", cancellationToken);
            var user = await FindTrackedUserAsync(id, cancellationToken);
            var assignments = await db.UserRoles.Where(assignment => assignment.UserId == id)
                .ToListAsync(cancellationToken);
            var role = roleCode is null ? null : await FindRoleAsync(roleCode, cancellationToken);
            var roleChanged = role is not null && (assignments.Count != 1 || assignments[0].RoleId != role.Id);
            var active = isActive ?? user.IsActive;
            var securityChanged = roleChanged || active != user.IsActive;
            var name = displayName is null ? user.DisplayName : RequiredText(displayName, 250, "invalid_display_name");
            var nameChanged = name != user.DisplayName;
            if (!securityChanged && !nameChanged)
            {
                return await GetUserAsync(id, cancellationToken);
            }

            if (user.IsActive && (!active || (roleChanged && role?.Code != AdminRole)))
            {
                await RequireOtherActiveAdminAsync(id, cancellationToken);
            }

            var store = await RequireStoreAsync(cancellationToken);
            var now = clock.GetUtcNow().UtcDateTime;
            if (roleChanged && role is not null)
            {
                db.UserRoles.RemoveRange(assignments.Where(assignment => assignment.RoleId != role.Id));
                if (assignments.All(assignment => assignment.RoleId != role.Id))
                {
                    db.UserRoles.Add(new UserRole { UserId = id, RoleId = role.Id });
                }
            }

            user.DisplayName = name;
            user.IsActive = active;
            user.UpdatedAtUtc = now;
            if (securityChanged)
            {
                user.SecurityVersion = checked(user.SecurityVersion + 1);
            }

            db.AuditLogs.Add(AdministrationAudit.Create(
                store.Id, actor.UserId, "UserUpdated", "User", id, actor.CorrelationId,
                now, AuditReason(reason), securityChanged ? "Account access changed" : "Display name changed"));
            await db.SaveChangesAsync(cancellationToken);
            if (securityChanged)
            {
                await RevokeSessionsAsync(user.Id, now, cancellationToken);
            }
            return await GetUserAsync(id, cancellationToken);
        }, cancellationToken);

    public Task<ManagedUser> ResetPasswordAsync(
        AdministratorActor actor, long id, string password, string? reason, CancellationToken cancellationToken) =>
        WithAdministrationLockAsync(async () =>
        {
            await CheckActorAsync(actor, "UserAdmin", cancellationToken);
            var user = await FindTrackedUserAsync(id, cancellationToken);
            var store = await RequireStoreAsync(cancellationToken);
            var now = clock.GetUtcNow().UtcDateTime;

            user.PasswordHash = passwordHasher.HashPassword(user, RequirePassword(password));
            user.MustChangePassword = true;
            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;
            user.UpdatedAtUtc = now;
            user.SecurityVersion = checked(user.SecurityVersion + 1);

            db.AuditLogs.Add(AdministrationAudit.Create(
                store.Id, actor.UserId, "UserPasswordReset", "User", id, actor.CorrelationId,
                now, AuditReason(reason)));
            await db.SaveChangesAsync(cancellationToken);
            await RevokeSessionsAsync(user.Id, now, cancellationToken);
            return await GetUserAsync(id, cancellationToken);
        }, cancellationToken);

    public Task<List<ManagedRole>> ListRolesAsync(CancellationToken cancellationToken) =>
        db.Roles.AsNoTracking().Where(role => SupportedRoles.Contains(role.Code)).OrderBy(role => role.Id)
            .Select(role => new ManagedRole(role.Id, role.Code, role.Name,
                (from assignment in db.RolePermissions
                 join permission in db.Permissions on assignment.PermissionId equals permission.Id
                 where assignment.RoleId == role.Id
                 orderby permission.Code
                 select permission.Code).ToList()))
            .ToListAsync(cancellationToken);

    public async Task<Store> ReadSettingsAsync(CancellationToken cancellationToken) =>
        await RequireStoreAsync(cancellationToken);

    public Task<Store> UpdateSettingsAsync(
        AdministratorActor actor, string? name, string? address, string? phone,
        string? reason, CancellationToken cancellationToken) =>
        WithAdministrationLockAsync(async () =>
        {
            await CheckActorAsync(actor, "SettingsWrite", cancellationToken);
            var configuredStore = await RequireStoreAsync(cancellationToken);
            var store = await db.Stores.SingleAsync(item => item.Id == configuredStore.Id, cancellationToken);
            var newName = name is null ? store.Name : RequiredText(name, 250, "invalid_store_name");
            var newAddress = address is null ? store.Address : OptionalText(address, 500, "invalid_store_address");
            var newPhone = phone is null ? store.Phone : OptionalText(phone, 30, "invalid_store_phone");
            if (store.Name == newName && store.Address == newAddress && store.Phone == newPhone)
            {
                return store;
            }

            var now = clock.GetUtcNow().UtcDateTime;
            store.Name = newName;
            store.Address = newAddress;
            store.Phone = newPhone;
            store.UpdatedAtUtc = now;
            store.UpdatedByUserId = actor.UserId;
            db.AuditLogs.Add(AdministrationAudit.Create(
                store.Id, actor.UserId, "StoreSettingsUpdated", "Store", store.Id, actor.CorrelationId,
                now, AuditReason(reason)));
            await db.SaveChangesAsync(cancellationToken);
            return store;
        }, cancellationToken);

    public async Task<AdministrationPage<AuditLog>> ListAuditAsync(
        int page, int pageSize, CancellationToken cancellationToken)
    {
        var store = await RequireStoreAsync(cancellationToken);
        var logs = db.AuditLogs.AsNoTracking().Where(log => log.StoreId == store.Id);
        var totalCount = await logs.LongCountAsync(cancellationToken);
        var items = await logs.OrderByDescending(log => log.OccurredAtUtc).ThenByDescending(log => log.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new AdministrationPage<AuditLog>(items, totalCount);
    }

    public Task<long> BootstrapAdminAsync(
        string username, string displayName, string password, string? storeName, CancellationToken cancellationToken) =>
        WithAdministrationLockAsync(async () =>
        {
            var role = await FindRoleAsync(AdminRole, cancellationToken);
            if (await db.UserRoles.AnyAsync(assignment => assignment.RoleId == role.Id, cancellationToken))
            {
                throw new AdministrationException(AdministrationFailure.Conflict, "admin_already_assigned");
            }

            var normalized = NormalizeUsername(username);
            if (await db.Users.AnyAsync(user => user.UsernameNormalized == normalized, cancellationToken))
            {
                throw new AdministrationException(AdministrationFailure.Conflict, "username_taken");
            }

            var stores = await db.Stores.OrderBy(store => store.Id).Take(2).ToListAsync(cancellationToken);
            if (stores.Count > 1)
            {
                throw new AdministrationException(AdministrationFailure.Unavailable, "single_store_required");
            }

            var user = CreateAccount(normalized, displayName, password);
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken);

            var store = stores.SingleOrDefault();
            if (store is null)
            {
                store = new Store { Name = RequiredText(storeName, 250, "bootstrap_store_name_required") };
                db.Stores.Add(store);
                await db.SaveChangesAsync(cancellationToken);
            }

            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            db.AuditLogs.Add(AdministrationAudit.Create(
                store.Id, null, "AdminBootstrapped", "User", user.Id, Guid.NewGuid(), clock.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(cancellationToken);
            return user.Id;
        }, cancellationToken);

    private IQueryable<ManagedUser> ProjectUsers(IQueryable<User> users) =>
        users.Select(user => new ManagedUser(
            user.Id, user.UsernameNormalized, user.DisplayName, user.IsActive, user.MustChangePassword,
            (from assignment in db.UserRoles
             join role in db.Roles on assignment.RoleId equals role.Id
             where assignment.UserId == user.Id
             orderby role.Code
             select role.Code).ToList()));

    private User CreateAccount(string normalizedUsername, string displayName, string password)
    {
        var user = new User
        {
            UsernameNormalized = normalizedUsername,
            DisplayName = RequiredText(displayName, 250, "invalid_display_name")
        };
        user.PasswordHash = passwordHasher.HashPassword(user, RequirePassword(password));
        return user;
    }

    private Task<User?> LockUserAsync(long id, CancellationToken cancellationToken) =>
        db.Users.FromSql($"SELECT * FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}")
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<User> FindTrackedUserAsync(long id, CancellationToken cancellationToken) =>
        await LockUserAsync(id, cancellationToken)
        ?? throw new AdministrationException(AdministrationFailure.NotFound, "user_not_found");

    private async Task<Role> FindRoleAsync(string roleCode, CancellationToken cancellationToken)
    {
        var canonical = SupportedRoles.SingleOrDefault(code => string.Equals(code, roleCode.Trim(), StringComparison.OrdinalIgnoreCase));
        if (canonical is null)
        {
            throw new AdministrationException(AdministrationFailure.InvalidInput, "invalid_role");
        }

        return await db.Roles.SingleOrDefaultAsync(role => role.Code == canonical, cancellationToken)
            ?? throw new AdministrationException(AdministrationFailure.Unavailable, "roles_not_seeded");
    }

    private async Task<Store> RequireStoreAsync(CancellationToken cancellationToken) =>
        await AdministrationStore.FindAsync(db, cancellationToken)
        ?? throw new AdministrationException(AdministrationFailure.Unavailable, "single_store_required");

    private async Task CheckActorAsync(AdministratorActor actor, string code, CancellationToken cancellationToken)
    {
        var user = await LockUserAsync(actor.UserId, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        if (user is null || !user.IsActive || user.MustChangePassword || user.SecurityVersion != actor.SecurityVersion
            || !await db.AuthSessions.AnyAsync(session => session.Id == actor.SessionId
                && session.UserId == actor.UserId && session.SecurityVersion == actor.SecurityVersion
                && session.RevokedAtUtc == null && session.ExpiresAtUtc > now, cancellationToken))
        {
            throw new AdministrationException(AdministrationFailure.Unauthorized, "invalid_admin_session");
        }

        var allowed = await (from assignment in db.UserRoles
                             join rolePermission in db.RolePermissions on assignment.RoleId equals rolePermission.RoleId
                             join permission in db.Permissions on rolePermission.PermissionId equals permission.Id
                             where assignment.UserId == actor.UserId && permission.Code == code
                             select assignment.RoleId).AnyAsync(cancellationToken);
        if (!allowed)
        {
            throw new AdministrationException(AdministrationFailure.Unauthorized, "invalid_admin_session");
        }
    }

    private async Task RequireOtherActiveAdminAsync(long id, CancellationToken cancellationToken)
    {
        var admins = from user in db.Users
                     join assignment in db.UserRoles on user.Id equals assignment.UserId
                     join role in db.Roles on assignment.RoleId equals role.Id
                     where user.IsActive && role.Code == AdminRole
                     select user.Id;
        if (await admins.ContainsAsync(id, cancellationToken)
            && !await admins.AnyAsync(adminId => adminId != id, cancellationToken))
        {
            throw new AdministrationException(AdministrationFailure.Conflict, "last_active_admin");
        }
    }

    private Task<int> RevokeSessionsAsync(long userId, DateTime now, CancellationToken cancellationToken) =>
        db.AuthSessions.Where(session => session.UserId == userId && session.RevokedAtUtc == null)
            .ExecuteUpdateAsync(update => update.SetProperty(
                session => session.RevokedAtUtc,
                session => session.CreatedAtUtc > now ? session.CreatedAtUtc : now), cancellationToken);

    private async Task<T> WithAdministrationLockAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlRawAsync(
                """
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = N'SalesManagement.Administration',
                    @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 5000;
                IF @result < 0 THROW 51040, N'Administration lock unavailable.', 1;
                """, cancellationToken);
            var result = await operation();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new AdministrationException(AdministrationFailure.Conflict, "administration_conflict");
        }
        catch (SqlException ex) when (ex.Number is 51040 or 1205)
        {
            throw new AdministrationException(AdministrationFailure.Conflict, "administration_conflict");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
        {
            throw new AdministrationException(AdministrationFailure.Conflict, "administration_conflict");
        }
    }

    private static string NormalizeUsername(string username) =>
        RequiredText(username.Trim().ToUpperInvariant(), 100, "invalid_username");

    private static string RequirePassword(string password) =>
        password.Length is >= 12 and <= 256 && !string.IsNullOrWhiteSpace(password)
            ? password
            : throw new AdministrationException(AdministrationFailure.InvalidInput, "invalid_password");

    private static string RequiredText(string? value, int maxLength, string code) =>
        OptionalText(value, maxLength, code)
        ?? throw new AdministrationException(AdministrationFailure.InvalidInput, code);

    private static string? OptionalText(string? value, int maxLength, string code)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        if (trimmed.Length > maxLength)
        {
            throw new AdministrationException(AdministrationFailure.InvalidInput, code);
        }
        return trimmed;
    }

    private static string? AuditReason(string? reason) => OptionalText(reason, 500, "invalid_reason");
}
