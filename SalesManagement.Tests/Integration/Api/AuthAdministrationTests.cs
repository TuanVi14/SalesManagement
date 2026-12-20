using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using SalesManagement.Contracts.Administration;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Contracts.Common;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Api;

public sealed class AuthAdministrationTests
{
    private const string AdminUsername = "t04-fixture-admin";
    private const string Users = "/api/v1/users";
    private const string Settings = "/api/v1/settings";
    private const string Roles = "/api/v1/roles";
    private const string Audit = "/api/v1/admin/audit";
    private const string Auth = "/api/v1/auth/";

    [Fact]
    public async Task AuthRejectsPlainHttp()
    {
        using var factory = new AuthFactory("", TimeProvider.System);
        using var http = CreateClient(factory, "http");
        using var rejected = await SendAsync(http, HttpMethod.Post, Auth + "login",
            new LoginRequest("synthetic", "synthetic"));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    [Fact]
    public async Task ProfileRequiresAnAuthenticatedSession()
    {
        using var factory = new AuthFactory("", TimeProvider.System);
        using var client = CreateClient(factory, "https");
        using var anonymous = await SendAsync(client, HttpMethod.Get, Auth + "me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var invalid = await SendAsync(client, HttpMethod.Get, Auth + "me", token: "invalid-test-credential");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
    }

    [AuthSqlFact]
    public async Task AuthAndAdministrationUseSqlServerPermissionsAndSessionState()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(AuthSqlFactAttribute.ConnectionVariable))
        {
            TrustServerCertificate = false,
            PersistSecurityInfo = false
        };
        if (connection.Encrypt == SqlConnectionEncryptOption.Optional)
        {
            connection.Encrypt = SqlConnectionEncryptOption.Mandatory;
        }

        var adminPassword = Environment.GetEnvironmentVariable(AuthSqlFactAttribute.PasswordVariable)!;
        Assert.InRange(adminPassword.Length, 12, 240);
        Assert.True(connection.InitialCatalog.StartsWith("SalesManagement_T04_", StringComparison.Ordinal)
            && connection.AttachDBFilename.Length == 0, "Specify a dedicated SalesManagement_T04_ database.");

        var clock = new TestClock();
        using var factory = new AuthFactory(connection.ConnectionString, clock);
        var adminId = await BootstrapFixtureAsync(factory, connection.InitialCatalog, adminPassword);
        using var client = CreateClient(factory, "https");

        using var unauthorized = await SendAsync(client, HttpMethod.Get, Users);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using var untrusted = await SendAsync(client, HttpMethod.Get, Users, token: "invalid-test-credential");
        Assert.Equal(HttpStatusCode.Unauthorized, untrusted.StatusCode);
        var admin = await LoginAsync(client, AdminUsername, adminPassword);
        Assert.False(admin.MustChangePassword);
        await CheckAdministrationAsync(client, admin, adminId);
        await CheckUserLifecycleAsync(client, admin, adminPassword, clock);
    }

    private static async Task<long> BootstrapFixtureAsync(AuthFactory factory, string databaseName, string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT DB_NAME();";
        Assert.Equal(databaseName, Assert.IsType<string>(await command.ExecuteScalarAsync()), ignoreCase: true);

        var normalized = AdminUsername.ToUpperInvariant();
        var account = await db.Users.AsNoTracking()
            .Where(user => user.UsernameNormalized == normalized)
            .Select(user => new { user.Id, user.MustChangePassword })
            .SingleOrDefaultAsync();
        var temporary = "T04-initial!" + password;
        var id = account?.Id ?? await scope.ServiceProvider.GetRequiredService<AdministrationService>()
            .BootstrapAdminAsync(AdminUsername, "Quản trị QA T04", temporary, "Cửa hàng QA T04", CancellationToken.None);

        if (account?.MustChangePassword != false)
        {
            using var client = CreateClient(factory, "https");
            var session = await LoginAsync(client, AdminUsername, temporary);
            Assert.True(session.MustChangePassword);
            using var blocked = await SendAsync(client, HttpMethod.Get, Users, token: session.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            using var changed = await SendAsync(client, HttpMethod.Post, Auth + "change-password",
                new ChangePasswordRequest(temporary, password), session.AccessToken);
            Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
            using var revoked = await SendAsync(client, HttpMethod.Post, Auth + "refresh", new RefreshRequest(session.RefreshToken));
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        }

        return id;
    }

    private static async Task CheckAdministrationAsync(HttpClient client, SessionResponse admin, long adminId)
    {
        using var rolesResponse = await SendAsync(client, HttpMethod.Get, Roles, token: admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, rolesResponse.StatusCode);
        var roles = await ReadAsync<RoleResponse[]>(rolesResponse);
        Assert.Equal(new[] { "Admin", "Cashier", "Warehouse" }, roles.Select(role => role.Code).Order(StringComparer.Ordinal));
        var adminPermissions = roles.Single(role => role.Code == "Admin").PermissionCodes;
        Assert.Equal(21, adminPermissions.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("UserAdmin", adminPermissions);
        Assert.DoesNotContain("UserAdmin", roles.Single(role => role.Code == "Cashier").PermissionCodes);
        var warehousePermissions = roles.Single(role => role.Code == "Warehouse").PermissionCodes;
        Assert.Equal(new[] { "CatalogRead", "InventoryCountDraft", "InventoryRead", "PurchasePost", "PurchaseReturnPost" },
            warehousePermissions.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("VoidDocument", warehousePermissions);

        using var previous = await SendAsync(client, HttpMethod.Get, Settings, token: admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, previous.StatusCode);
        var original = await ReadAsync<StoreSettingsResponse>(previous);
        await AssertProfileAsync(client, admin, AdminUsername, "Admin", adminPermissions, original.Name);
        var marker = "T04 QA " + Guid.NewGuid().ToString("N");
        using var updated = await SendAsync(client, HttpMethod.Patch, Settings,
            new
            {
                name = marker,
                address = "Địa chỉ giả lập",
                reason = marker,
                userId = adminId + 100_000
            }, admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(marker, (await ReadAsync<StoreSettingsResponse>(updated)).Name);

        using var auditResponse = await SendAsync(client, HttpMethod.Get, Audit, token: admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, auditResponse.StatusCode);
        var audit = await ReadAsync<PagedResult<AuditLogResponse>>(auditResponse);
        Assert.Contains(audit.Items, entry => entry.UserId == adminId && entry.Action == "StoreSettingsUpdated"
            && entry.EntityId == original.Id && entry.Reason == marker && entry.CorrelationId != Guid.Empty);
        using var restored = await SendAsync(client, HttpMethod.Patch, Settings,
            new UpdateStoreSettingsRequest(original.Name, original.Address ?? "", original.Phone ?? "",
                "T04 restore synthetic settings"), admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.Equal(original, await ReadAsync<StoreSettingsResponse>(restored));
    }

    private static async Task CheckUserLifecycleAsync(
        HttpClient client, SessionResponse admin, string adminPassword, TestClock clock)
    {
        var username = "t04-cashier-" + Guid.NewGuid().ToString("N");
        var firstPassword = CreateFixturePassword();
        var newPassword = CreateFixturePassword();
        using var invalidRole = await SendAsync(client, HttpMethod.Post, Users,
            new CreateUserRequest
            {
                Username = username,
                DisplayName = "Thu ngân QA",
                RoleCode = "UnsupportedTestRole",
                InitialPassword = firstPassword
            }, admin.AccessToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidRole.StatusCode);

        using var created = await SendAsync(client, HttpMethod.Post, Users,
            new CreateUserRequest
            {
                Username = username,
                DisplayName = "Thu ngân QA",
                RoleCode = "Cashier",
                InitialPassword = firstPassword
            }, admin.AccessToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var employee = await ReadAsync<UserResponse>(created);
        Assert.True(employee.MustChangePassword);
        using var detail = await SendAsync(client, HttpMethod.Get, $"{Users}/{employee.Id}", token: admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var body = await detail.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityVersion", body, StringComparison.OrdinalIgnoreCase);
        Assert.False(body.Contains(firstPassword, StringComparison.Ordinal), "User DTO contains the initial password.");

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await AssertUnauthorizedLoginAsync(client, username, "not-the-password");
        }
        await AssertUnauthorizedLoginAsync(client, username, firstPassword);
        clock.Advance(TimeSpan.FromMinutes(16));

        var initial = await LoginAsync(client, username, firstPassword);
        Assert.True(initial.MustChangePassword);
        using var mustChange = await SendAsync(client, HttpMethod.Get, Auth + "me", token: initial.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, mustChange.StatusCode);
        using var wrongPassword = await SendAsync(client, HttpMethod.Post, Auth + "change-password",
            new ChangePasswordRequest("incorrect-current-password", newPassword), initial.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        using var changeError = System.Text.Json.JsonDocument.Parse(await wrongPassword.Content.ReadAsStringAsync());
        Assert.Equal("invalid_current_password", changeError.RootElement.GetProperty("code").GetString());
        using var changed = await SendAsync(client, HttpMethod.Post, Auth + "change-password",
            new ChangePasswordRequest(firstPassword, newPassword), initial.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        await AssertUnauthorizedLoginAsync(client, username, firstPassword);
        var session = await LoginAsync(client, username, newPassword);
        Assert.False(session.MustChangePassword);

        var profileVerifier = await LoginAsync(client, AdminUsername, adminPassword);
        using var rolesResponse = await SendAsync(client, HttpMethod.Get, Roles, token: profileVerifier.AccessToken);
        Assert.Equal(HttpStatusCode.OK, rolesResponse.StatusCode);
        var roles = await ReadAsync<RoleResponse[]>(rolesResponse);
        using var settingsResponse = await SendAsync(client, HttpMethod.Get, Settings, token: profileVerifier.AccessToken);
        Assert.Equal(HttpStatusCode.OK, settingsResponse.StatusCode);
        var storeName = (await ReadAsync<StoreSettingsResponse>(settingsResponse)).Name;
        await AssertProfileAsync(client, session, username, "Cashier",
            roles.Single(role => role.Code == "Cashier").PermissionCodes, storeName);
        await AssertAdministrationForbiddenAsync(client, session.AccessToken);

        var refresh = new RefreshRequest(session.RefreshToken);
        var rotated = await Task.WhenAll(SendAsync(client, HttpMethod.Post, Auth + "refresh", refresh),
            SendAsync(client, HttpMethod.Post, Auth + "refresh", refresh));
        using var winner = Assert.Single(rotated, reply => reply.StatusCode == HttpStatusCode.OK);
        using var loser = Assert.Single(rotated, reply => reply.StatusCode == HttpStatusCode.Unauthorized);
        var replacement = await ReadAsync<SessionResponse>(winner);
        Assert.False(string.Equals(session.RefreshToken, replacement.RefreshToken, StringComparison.Ordinal),
            "Refresh rotation returned the previous credential.");
        Assert.Equal(session.RefreshTokenExpiresAtUtc, replacement.RefreshTokenExpiresAtUtc);
        using var oldAccess = await SendAsync(client, HttpMethod.Post, Auth + "logout", token: session.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, oldAccess.StatusCode);
        using var logout = await SendAsync(client, HttpMethod.Post, Auth + "logout", token: replacement.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var afterLogout = await SendAsync(client, HttpMethod.Post, Auth + "refresh",
            new RefreshRequest(replacement.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);

        var expiring = await LoginAsync(client, username, newPassword);
        clock.Advance(TimeSpan.FromMinutes(16));
        using var expiredAccess = await SendAsync(client, HttpMethod.Post, Auth + "logout", token: expiring.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, expiredAccess.StatusCode);
        using var refreshedAfterAccessExpiry = await SendAsync(client, HttpMethod.Post, Auth + "refresh",
            new RefreshRequest(expiring.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshedAfterAccessExpiry.StatusCode);
        var refreshed = await ReadAsync<SessionResponse>(refreshedAfterAccessExpiry);
        Assert.Equal(expiring.RefreshTokenExpiresAtUtc, refreshed.RefreshTokenExpiresAtUtc);
        clock.Advance(TimeSpan.FromHours(8));
        using var expiredRefresh = await SendAsync(client, HttpMethod.Post, Auth + "refresh",
            new RefreshRequest(refreshed.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, expiredRefresh.StatusCode);

        var freshAdmin = await LoginAsync(client, AdminUsername, adminPassword);
        var beforeRoleChange = await LoginAsync(client, username, newPassword);
        using var changedRole = await SendAsync(client, HttpMethod.Patch, $"{Users}/{employee.Id}",
            new UpdateUserRequest(RoleCode: "Warehouse", Reason: "T04 fixture role change"), freshAdmin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, changedRole.StatusCode);
        Assert.Equal("Warehouse", Assert.Single((await ReadAsync<UserResponse>(changedRole)).RoleCodes));
        using var oldRoleAccess = await SendAsync(client, HttpMethod.Get, Users, token: beforeRoleChange.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, oldRoleAccess.StatusCode);
        using var oldProfile = await SendAsync(client, HttpMethod.Get, Auth + "me", token: beforeRoleChange.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, oldProfile.StatusCode);
        using var oldRoleRefresh = await SendAsync(client, HttpMethod.Post, Auth + "refresh",
            new RefreshRequest(beforeRoleChange.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, oldRoleRefresh.StatusCode);

        var warehouseSession = await LoginAsync(client, username, newPassword);
        Assert.False(warehouseSession.MustChangePassword);
        await AssertProfileAsync(client, warehouseSession, username, "Warehouse",
            roles.Single(role => role.Code == "Warehouse").PermissionCodes, storeName);
        await AssertAdministrationForbiddenAsync(client, warehouseSession.AccessToken);

        var resetPassword = CreateFixturePassword();
        using var reset = await SendAsync(client, HttpMethod.Post, $"{Users}/{employee.Id}/reset-password",
            new ResetUserPasswordRequest { NewPassword = resetPassword, Reason = "T04 fixture reset" }, freshAdmin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True((await ReadAsync<UserResponse>(reset)).MustChangePassword);
        await AssertUnauthorizedLoginAsync(client, username, newPassword);
        using var resetRevoked = await SendAsync(client, HttpMethod.Post, Auth + "refresh",
            new RefreshRequest(warehouseSession.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, resetRevoked.StatusCode);

        var activeSession = await LoginAsync(client, username, resetPassword);
        Assert.True(activeSession.MustChangePassword);
        using var disabled = await SendAsync(client, HttpMethod.Patch, $"{Users}/{employee.Id}",
            new UpdateUserRequest(IsActive: false, Reason: "T04 fixture disabled"), freshAdmin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        await AssertUnauthorizedLoginAsync(client, username, resetPassword);
        using var disabledAccess = await SendAsync(client, HttpMethod.Post, Auth + "logout", token: activeSession.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, disabledAccess.StatusCode);
    }

    private static async Task AssertProfileAsync(HttpClient client, SessionResponse session, string username,
        string roleCode, IEnumerable<string> permissions, string storeName)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Auth + "me", token: session.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await ReadAsync<SessionProfileResponse>(response);
        Assert.Equal(username, profile.Username, ignoreCase: true);
        Assert.False(string.IsNullOrWhiteSpace(profile.DisplayName));
        Assert.Equal(storeName, profile.StoreName);
        Assert.Equal(roleCode, Assert.Single(profile.RoleCodes));
        Assert.Equal(permissions.Order(StringComparer.Ordinal), profile.PermissionCodes.Order(StringComparer.Ordinal));
    }

    private static async Task AssertAdministrationForbiddenAsync(HttpClient client, string accessToken)
    {
        foreach (var forbiddenPath in new[] { Users, Roles, Settings, Audit })
        {
            using var forbidden = await SendAsync(client, HttpMethod.Get, forbiddenPath, token: accessToken);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }
    }

    private static string CreateFixturePassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));

    private static async Task<SessionResponse> LoginAsync(HttpClient client, string username, string password)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Auth + "login", new LoginRequest(username, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<SessionResponse>(response);
    }

    private static async Task AssertUnauthorizedLoginAsync(HttpClient client, string username, string password)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Auth + "login", new LoginRequest(username, password));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string path, object? requestBody = null, string? token = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (requestBody is not null)
        {
            request.Content = JsonContent.Create(requestBody, requestBody.GetType());
        }
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return await client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class =>
        Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());

    private static HttpClient CreateClient(AuthFactory factory, string scheme) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"{scheme}://localhost"),
            AllowAutoRedirect = false
        });

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _utcNow = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan duration) => _utcNow += duration;
    }

    private sealed class AuthFactory(string connectionString, TimeProvider clock) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging => logging.AddFilter<EventLogLoggerProvider>(_ => false));
            var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SalesManagement"] = connectionString,
                    ["Auth:SigningKeyBase64"] = signingKey
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(clock);
            });
        }
    }
}

internal sealed class AuthSqlFactAttribute : FactAttribute
{
    internal const string ConnectionVariable = "SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION";
    internal const string PasswordVariable = "SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD";

    public AuthSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable))
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PasswordVariable)))
        {
            Skip = $"Set {ConnectionVariable} and {PasswordVariable} to run the dedicated SQL Server auth test.";
        }
    }
}
