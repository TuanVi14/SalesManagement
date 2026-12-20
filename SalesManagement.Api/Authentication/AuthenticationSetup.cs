using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Authentication;

internal static class AuthenticationSetup
{
    internal const string SessionOnlyPolicy = "AuthenticatedSession";
    internal const string ThrottlePolicy = "AuthPerSource";
    internal const string UsernameClaim = "preferred_username";

    private static readonly string[] Permissions =
    [
        "CatalogRead", "CatalogWrite", "OpeningPost", "SalePost", "SaleReturnPost",
        "PurchasePost", "PurchaseReturnPost", "CashReceiptPost", "CashExpensePost",
        "InventoryRead", "InventoryCountDraft", "InventoryAdjustPost", "VoidDocument",
        "DebtReadAll", "CashReport", "ProfitReport", "CostRead", "UserAdmin",
        "BackupManage", "AuditRead", "SettingsWrite"
    ];

    public static IServiceCollection AddSalesManagementAuthentication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AccessTokens>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<UnknownUserPassword>();
        services.AddScoped<AuthService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<AccessTokens>((options, accessTokens) =>
            {
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = accessTokens.GetValidationParameters();
                options.Events = new JwtBearerEvents { OnTokenValidated = ValidateSessionAsync };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(SessionOnlyPolicy, policy => policy.RequireAuthenticatedUser());
            var passwordChanged = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(AccessTokens.PasswordChangeClaim, "false")
                .Build();

            options.DefaultPolicy = passwordChanged;
            options.FallbackPolicy = passwordChanged;

            foreach (var permission in Permissions)
            {
                options.AddPolicy(permission, policy =>
                    policy.Combine(passwordChanged).RequireClaim(AccessTokens.PermissionClaim, permission));
            }
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(ThrottlePolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        return services;
    }

    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var claims = context.Principal!;
        if (!long.TryParse(claims.FindFirstValue(JwtRegisteredClaimNames.Sub), NumberStyles.None, CultureInfo.InvariantCulture, out var userId)
            || !long.TryParse(claims.FindFirstValue(AccessTokens.SessionClaim), NumberStyles.None, CultureInfo.InvariantCulture, out var sessionId)
            || !int.TryParse(claims.FindFirstValue(AccessTokens.VersionClaim), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            context.Fail("Invalid session.");
            return;
        }

        var services = context.HttpContext.RequestServices;
        var db = services.GetRequiredService<AppDbContext>();
        var clock = services.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().UtcDateTime;
        var cancellationToken = context.HttpContext.RequestAborted;

        var user = await (
            from session in db.AuthSessions
            join account in db.Users on session.UserId equals account.Id
            where session.Id == sessionId && session.UserId == userId && session.RevokedAtUtc == null
                && session.ExpiresAtUtc > now && session.SecurityVersion == version
                && account.IsActive && account.SecurityVersion == version
            select new { account.UsernameNormalized, account.DisplayName, account.MustChangePassword })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            context.Fail("Invalid session.");
            return;
        }

        var identity = (ClaimsIdentity)claims.Identity!;
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, userId.ToString(CultureInfo.InvariantCulture)));
        identity.AddClaim(new Claim(ClaimTypes.Name, user.DisplayName));
        identity.AddClaim(new Claim(UsernameClaim, user.UsernameNormalized));
        identity.AddClaim(new Claim(AccessTokens.PasswordChangeClaim, user.MustChangePassword ? "true" : "false"));

        if (!user.MustChangePassword)
        {
            var permissions = await (
                from assignment in db.UserRoles
                join grant in db.RolePermissions on assignment.RoleId equals grant.RoleId
                join permission in db.Permissions on grant.PermissionId equals permission.Id
                where assignment.UserId == userId
                select permission.Code).Distinct().ToListAsync(cancellationToken);

            identity.AddClaims(permissions.Select(code => new Claim(AccessTokens.PermissionClaim, code)));
        }
    }
}
