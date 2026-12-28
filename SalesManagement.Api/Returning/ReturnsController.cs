using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Returning;

namespace SalesManagement.Api.Returning;

[ApiController]
[Route("api/v1/documents/returns/{kind}")]
[Authorize]
public sealed class ReturnsController(ReturnsService returns, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List(string kind, [FromQuery, StringLength(250)] string? search,
        [FromQuery, Range(0, 3)] short? status, [FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(kind, async type => Ok(await returns.ListAsync(type, search, status, fromDate, toDate, page, pageSize, ct)));

    [HttpGet("originals")]
    public Task<IActionResult> ListOrigins(string kind, [FromQuery, StringLength(250)] string? search,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(kind, async type => Ok(await returns.ListOriginsAsync(type, search, page, pageSize, ct)));

    [HttpGet("originals/{id:long}")]
    public Task<IActionResult> GetOrigin(string kind, long id, CancellationToken ct) =>
        ExecuteAsync(kind, async type => Ok(await returns.GetOriginAsync(type, id, ct)));

    [HttpGet("{id:long}")]
    public Task<IActionResult> Get(string kind, long id, CancellationToken ct) =>
        ExecuteAsync(kind, async type => Ok(await returns.GetAsync(type, id, await HasAsync("CostRead"), ct)));

    [HttpPost("preview")]
    [RequestSizeLimit(100_000)]
    public Task<IActionResult> Preview(string kind, ReturnDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(kind, async type => Ok(await returns.PreviewAsync(type, input, await HasAsync("CostRead"), ct)));

    [HttpPost]
    [RequestSizeLimit(100_000)]
    public Task<IActionResult> Create(string kind, ReturnDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(kind, async type =>
        {
            var draft = await returns.SaveDraftAsync(type, null, input, ActorId, await HasAsync("CostRead"), ct);
            return CreatedAtAction(nameof(Get), new { kind, id = draft.Id }, draft);
        });

    [HttpPatch("{id:long}")]
    [RequestSizeLimit(100_000)]
    public Task<IActionResult> Update(string kind, long id, ReturnDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(kind, async type => Ok(await returns.SaveDraftAsync(type, id, input, ActorId, await HasAsync("CostRead"), ct)));

    [HttpPost("{id:long}/post")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Post(string kind, long id, PostReturnRequest input, CancellationToken ct) =>
        ExecuteAsync(kind, async type =>
        {
            var canRefund = await HasAsync(type == ReturnPosting.SaleReturn ? "CashExpensePost" : "CashReceiptPost");
            return Ok(await returns.PostAsync(type, id, input, ActorId, IdempotencyKey, await HasAsync("CostRead"), canRefund, ct));
        });

    private async Task<IActionResult> ExecuteAsync(string kind, Func<short, Task<IActionResult>> action)
    {
        try
        {
            var type = kind.ToLowerInvariant() switch
            {
                "sale" => ReturnPosting.SaleReturn,
                "purchase" => ReturnPosting.PurchaseReturn,
                _ => throw new OperationFailure(404, "return_invalid_type")
            };
            if (!await HasAsync(type == ReturnPosting.SaleReturn ? "SaleReturnPost" : "PurchaseReturnPost"))
                return Forbid();
            return await action(type);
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

    private async Task<bool> HasAsync(string permission) => (await authorization.AuthorizeAsync(User, permission)).Succeeded;

    private long ActorId => long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
        CultureInfo.InvariantCulture, out var actor) ? actor : throw new OperationFailure(401, "invalid_session");

    private Guid IdempotencyKey
    {
        get
        {
            var keys = Request.Headers["Idempotency-Key"];
            if (keys.Count == 1 && Guid.TryParseExact(keys[0], "D", out var key) && key != Guid.Empty)
                return key;
            throw new OperationFailure(422, "idempotency_key_required", "idempotencyKey");
        }
    }
}
