using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Payments;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Payments;

[ApiController]
[Authorize]
[Route("api/v1/payments")]
public sealed class PaymentsController(PaymentService payments, PaymentQueries queries, AppDbContext db,
    IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List([FromQuery] short? purpose, [FromQuery, Range(0, 3)] short? status,
        [FromQuery] long? partnerId, [FromQuery] long? cashAccountId, [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate, [FromQuery, StringLength(250)] string? search,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async (storeId, _, access) => Ok(await queries.ListAsync(storeId, access, purpose, status, partnerId,
            cashAccountId, fromDate, toDate, search, page, pageSize, ct)), ct);

    [HttpGet("{id:long}")]
    public Task<IActionResult> Get(long id, CancellationToken ct) =>
        ExecuteAsync(async (storeId, _, access) => Ok(await queries.GetAsync(storeId, access, id, ct)), ct);

    [HttpGet("open-debts")]
    public Task<IActionResult> OpenDebts([FromQuery] long partnerId, [FromQuery] short direction,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async (storeId, _, access) =>
            Ok(await queries.ListOpenDebtsAsync(storeId, access, partnerId, direction, page, pageSize, ct)), ct);

    [HttpGet("fifo")]
    public Task<IActionResult> Fifo([FromQuery] long partnerId, [FromQuery] short direction, [FromQuery] decimal amount,
        [FromQuery] DateOnly? businessDate, CancellationToken ct) =>
        ExecuteAsync(async (storeId, _, access) =>
            Ok(await queries.SuggestAsync(storeId, access, partnerId, direction, amount, businessDate, ct)), ct);

    [HttpPost]
    [RequestSizeLimit(100_000)]
    public Task<IActionResult> Create(PaymentDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(async (storeId, actorId, access) =>
        {
            var draft = await payments.SaveDraftAsync(storeId, actorId, access, null, input, ct);
            return CreatedAtAction(nameof(Get), new { id = draft.Id }, draft);
        }, ct);

    [HttpPatch("{id:long}")]
    [RequestSizeLimit(100_000)]
    public Task<IActionResult> Update(long id, PaymentDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(async (storeId, actorId, access) =>
            Ok(await payments.SaveDraftAsync(storeId, actorId, access, id, input, ct)), ct);

    [HttpPost("{id:long}/post")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Post(long id, PostPaymentRequest input, CancellationToken ct) =>
        ExecuteAsync(async (storeId, actorId, access) =>
            Ok(await payments.PostAsync(storeId, actorId, access, id, input, ReadIdempotencyKey(), ct)), ct);

    private async Task<IActionResult> ExecuteAsync(Func<long, long, PaymentAccess, Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            var canReceive = (await authorization.AuthorizeAsync(User, "CashReceiptPost")).Succeeded;
            var canExpense = (await authorization.AuthorizeAsync(User, "CashExpensePost")).Succeeded;
            if (!canReceive && !canExpense)
                return Forbid();
            if (!long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
                CultureInfo.InvariantCulture, out var actorId) || actorId <= 0)
                throw new OperationFailure(401, "invalid_session");

            var store = await AdministrationStore.FindAsync(db, ct)
                ?? throw new OperationFailure(503, "single_store_required");
            var isAdmin = await (from user in db.Users
                                 join assignment in db.UserRoles on user.Id equals assignment.UserId
                                 join role in db.Roles on assignment.RoleId equals role.Id
                                 where user.Id == actorId && user.IsActive && !user.MustChangePassword && role.Code == "Admin"
                                 select assignment).AnyAsync(ct);
            var access = new PaymentAccess(canReceive, canExpense, isAdmin);
            return await action(store.Id, actorId, access);
        }
        catch (OperationFailure failure)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = failure.Code };
            if (failure.Field is { } field)
                extensions["fieldErrors"] = new Dictionary<string, string[]> { [field] = [failure.Code] };
            return Problem(statusCode: failure.Status, extensions: extensions);
        }
        catch (Exception failure) when (CatalogService.UnderlyingSqlError(failure) is not null)
        {
            return Problem(statusCode: 503, extensions: new Dictionary<string, object?> { ["code"] = "operation_storage_unavailable" });
        }
    }

    private Guid ReadIdempotencyKey()
    {
        var keys = Request.Headers["Idempotency-Key"];
        if (keys.Count == 1 && Guid.TryParseExact(keys[0], "D", out var key) && key != Guid.Empty)
            return key;
        throw new OperationFailure(422, "idempotency_key_required", "idempotencyKey");
    }
}
