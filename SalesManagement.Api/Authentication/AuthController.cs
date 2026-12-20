using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SalesManagement.Contracts.Authentication;

namespace SalesManagement.Api.Authentication;

[ApiController]
[Route("api/v1/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(8192)]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting(AuthenticationSetup.ThrottlePolicy)]
    [HttpPost("login")]
    public async Task<ActionResult<SessionResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        if (!auth.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var session = await auth.LoginAsync(request, ct);
        return session is null ? Unauthorized() : Ok(session);
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthenticationSetup.ThrottlePolicy)]
    [HttpPost("refresh")]
    public async Task<ActionResult<SessionResponse>> Refresh(RefreshRequest request, CancellationToken ct)
    {
        if (!auth.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var session = await auth.RefreshAsync(request, ct);
        return session is null ? Unauthorized() : Ok(session);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<SessionProfileResponse>> GetProfile(CancellationToken ct)
    {
        var profile = await auth.GetProfileAsync(User, ct);
        return profile is null ? StatusCode(StatusCodes.Status503ServiceUnavailable) : Ok(profile);
    }

    [Authorize(Policy = AuthenticationSetup.SessionOnlyPolicy)]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        return await auth.LogoutAsync(User, ct) ? NoContent() : Unauthorized();
    }

    [Authorize(Policy = AuthenticationSetup.SessionOnlyPolicy)]
    [EnableRateLimiting(AuthenticationSetup.ThrottlePolicy)]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Mật khẩu mới phải khác mật khẩu hiện tại.");
        }

        return (await auth.ChangePasswordAsync(User, request, ct)) switch
        {
            PasswordChangeResult.Success => NoContent(),
            PasswordChangeResult.IncorrectCurrentPassword => Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Mật khẩu hiện tại không đúng.",
                extensions: new Dictionary<string, object?> { ["code"] = "invalid_current_password" }),
            _ => Unauthorized()
        };
    }
}
