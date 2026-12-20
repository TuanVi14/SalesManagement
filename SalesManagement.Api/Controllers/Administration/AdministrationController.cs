using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Authentication;
using SalesManagement.Contracts.Administration;
using SalesManagement.Contracts.Common;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;

namespace SalesManagement.Api.Controllers.Administration;

[ApiController]
[Route("api/v1")]
public sealed class AdministrationController(AdministrationService administration) : ControllerBase
{
    [HttpGet("users")]
    [Authorize(Policy = "UserAdmin")]
    public Task<IActionResult> ListUsers(
        [FromQuery, Range(1, 1000000)] int page = 1,
        [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var users = await administration.ListUsersAsync(page, pageSize, cancellationToken);
            return Ok(new PagedResult<UserResponse>(
                users.Items.Select(ToUserResponse).ToArray(), page, pageSize, users.TotalCount));
        });

    [HttpGet("users/{id:long}")]
    [Authorize(Policy = "UserAdmin")]
    public Task<IActionResult> GetUser(long id, CancellationToken cancellationToken) =>
        ExecuteAsync(async () => Ok(ToUserResponse(await administration.GetUserAsync(id, cancellationToken))));

    [HttpPost("users")]
    [Authorize(Policy = "UserAdmin")]
    public Task<IActionResult> CreateUser(CreateUserRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var user = await administration.CreateUserAsync(
                GetActor(), request.Username, request.DisplayName, request.RoleCode,
                request.InitialPassword, request.Reason, cancellationToken);
            return CreatedAtAction(nameof(GetUser), new { id = user.Id }, ToUserResponse(user));
        });

    [HttpPatch("users/{id:long}")]
    [Authorize(Policy = "UserAdmin")]
    public Task<IActionResult> UpdateUser(long id, UpdateUserRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async () => Ok(ToUserResponse(await administration.UpdateUserAsync(
            GetActor(), id, request.DisplayName, request.RoleCode, request.IsActive, request.Reason, cancellationToken))));

    [HttpPost("users/{id:long}/reset-password")]
    [Authorize(Policy = "UserAdmin")]
    public Task<IActionResult> ResetUserPassword(
        long id, ResetUserPasswordRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async () => Ok(ToUserResponse(await administration.ResetPasswordAsync(
            GetActor(), id, request.NewPassword, request.Reason, cancellationToken))));

    [HttpGet("roles")]
    [Authorize(Policy = "UserAdmin")]
    public Task<IActionResult> ListRoles(CancellationToken cancellationToken) =>
        ExecuteAsync(async () => Ok((await administration.ListRolesAsync(cancellationToken))
            .Select(role => new RoleResponse(role.Id, role.Code, role.Name, role.PermissionCodes)).ToArray()));

    [HttpGet("settings")]
    [Authorize(Policy = "SettingsWrite")]
    public Task<IActionResult> GetSettings(CancellationToken cancellationToken) =>
        ExecuteAsync(async () => Ok(ToStoreResponse(await administration.ReadSettingsAsync(cancellationToken))));

    [HttpPatch("settings")]
    [Authorize(Policy = "SettingsWrite")]
    public Task<IActionResult> UpdateSettings(UpdateStoreSettingsRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async () => Ok(ToStoreResponse(await administration.UpdateSettingsAsync(
            GetActor(), request.Name, request.Address, request.Phone, request.Reason, cancellationToken))));

    [HttpGet("admin/audit")]
    [Authorize(Policy = "AuditRead")]
    public Task<IActionResult> ListAudit(
        [FromQuery, Range(1, 1000000)] int page = 1,
        [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var audit = await administration.ListAuditAsync(page, pageSize, cancellationToken);
            return Ok(new PagedResult<AuditLogResponse>(
                audit.Items.Select(ToAuditResponse).ToArray(), page, pageSize, audit.TotalCount));
        });

    private AdministratorActor GetActor()
    {
        if (!long.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var userId)
            || !long.TryParse(User.FindFirst(AccessTokens.SessionClaim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var sessionId)
            || !int.TryParse(User.FindFirst(AccessTokens.VersionClaim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            throw new AdministrationException(AdministrationFailure.Unauthorized, "invalid_admin_session");
        }

        var correlation = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId)
            ? traceId : Guid.NewGuid();
        return new AdministratorActor(userId, sessionId, version, correlation);
    }

    private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (AdministrationException exception)
        {
            var status = exception.Failure switch
            {
                AdministrationFailure.InvalidInput => StatusCodes.Status422UnprocessableEntity,
                AdministrationFailure.Unauthorized => StatusCodes.Status401Unauthorized,
                AdministrationFailure.NotFound => StatusCodes.Status404NotFound,
                AdministrationFailure.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status503ServiceUnavailable
            };
            return Problem(statusCode: status, extensions: new Dictionary<string, object?>
            {
                ["code"] = exception.Code
            });
        }
    }

    private static UserResponse ToUserResponse(ManagedUser user) =>
        new(user.Id, user.Username, user.DisplayName, user.IsActive, user.MustChangePassword, user.RoleCodes);

    private static StoreSettingsResponse ToStoreResponse(Store store) =>
        new(store.Id, store.Name, store.Address, store.Phone, store.Currency, store.TimeZone);

    private static AuditLogResponse ToAuditResponse(AuditLog audit) =>
        new(audit.Id, audit.UserId, audit.Action, audit.EntityType, audit.EntityId, audit.CorrelationId,
            DateTime.SpecifyKind(audit.OccurredAtUtc, DateTimeKind.Utc), audit.Reason, audit.ChangeSummary);
}
