using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Api.Authentication;

public sealed class AccessTokens(IConfiguration configuration, TimeProvider clock)
{
    public const string SessionClaim = "sid";
    public const string VersionClaim = "ver";
    public const string PermissionClaim = "perm";
    public const string PasswordChangeClaim = "pwd_change";
    private const string Algorithm = SecurityAlgorithms.HmacSha256;

    private readonly SymmetricSecurityKey? signingKey = ReadKey(configuration["Auth:SigningKeyBase64"]);
    private readonly string issuer = configuration["Auth:Issuer"] ?? "SalesManagement";
    private readonly string audience = configuration["Auth:Audience"] ?? "SalesManagement.Api";

    public bool IsConfigured => signingKey is not null;

    public TokenValidationParameters GetValidationParameters() => new()
    {
        ValidateIssuer = true,
        ValidIssuer = issuer,
        ValidateAudience = true,
        ValidAudience = audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = signingKey,
        RequireSignedTokens = true,
        RequireExpirationTime = true,
        ValidateLifetime = true,
        ValidAlgorithms = [Algorithm],
        ClockSkew = TimeSpan.Zero,
        LifetimeValidator = (notBefore, expires, _, _) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return notBefore.HasValue && expires.HasValue && notBefore <= now && expires > now
                && notBefore < expires;
        }
    };

    public SessionResponse Issue(User user, AuthSession session, string refreshToken, DateTimeOffset now)
    {
        var refreshExpiry = new DateTimeOffset(session.ExpiresAtUtc, TimeSpan.Zero);
        var accessExpiry = now.AddMinutes(15);
        if (accessExpiry > refreshExpiry)
        {
            accessExpiry = refreshExpiry;
        }

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
            new Claim(SessionClaim, session.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(VersionClaim, user.SecurityVersion.ToString(CultureInfo.InvariantCulture))
        };

        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            now.UtcDateTime,
            accessExpiry.UtcDateTime,
            new SigningCredentials(signingKey!, Algorithm));

        return new SessionResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            refreshToken,
            DateTimeOffset.FromUnixTimeSeconds(accessExpiry.ToUnixTimeSeconds()),
            refreshExpiry,
            user.MustChangePassword);
    }

    private static SymmetricSecurityKey? ReadKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            return bytes.Length >= 32 ? new SymmetricSecurityKey(bytes) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
