using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Catalog;
using SalesManagement.Contracts.Opening;

namespace SalesManagement.Api.Opening;

[ApiController]
[Route("api/v1/opening-batches")]
[Authorize(Policy = "OpeningPost")]
public sealed class OpeningController(OpeningService opening) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List(
        [FromQuery, Range(1, 1_000_000)] int page = 1,
        [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async () =>
        {
            await opening.RequireAdminAsync(ActorId, ct);
            return Ok(await opening.ListAsync(page, pageSize, ct));
        });

    [HttpGet("{id:long}")]
    public Task<IActionResult> Get(long id, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await opening.GetAsync(id, ActorId, ct)));

    [HttpPost]
    [RequestSizeLimit(2_000_000)]
    public Task<IActionResult> Preview(OpeningPreviewRequest request, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var preview = await opening.PreviewAsync(request, ActorId, ReadKey(required: false), ct);
            return preview.Batch is { } batch ? CreatedAtAction(nameof(Get), new { id = batch.Id }, preview) : Ok(preview);
        });

    [HttpPost("{id:long}/post")]
    [RequestSizeLimit(2_000_000)]
    public Task<IActionResult> Post(long id, OpeningPostRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await opening.PostAsync(id, request, ActorId, ReadKey(required: true), ct)));

    [HttpGet("{id:long}/reconciliation")]
    public Task<IActionResult> Reconciliation(long id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await opening.RequireAdminAsync(ActorId, ct);
            return Ok(await opening.ReconcileAsync(id, ct));
        });

    private long ActorId => long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
        CultureInfo.InvariantCulture, out var actor) ? actor : throw new OperationFailure(401, "invalid_session");

    private Guid ReadKey(bool required)
    {
        var keys = Request.Headers["Idempotency-Key"];
        if (keys.Count == 0 && !required)
            return Guid.NewGuid();
        if (keys.Count == 1 && Guid.TryParseExact(keys[0], "D", out var key) && key != Guid.Empty)
            return key;
        throw new OperationFailure(422, "idempotency_key_required", "idempotencyKey");
    }

    private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (OperationFailure error)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
            if (error.Field is { } field)
                extensions["fieldErrors"] = new Dictionary<string, string[]> { [field] = [error.Code] };
            return Problem(statusCode: error.Status, extensions: extensions);
        }
        catch (Exception error) when (CatalogService.UnderlyingSqlError(error) is not null)
        {
            return Problem(statusCode: 503, extensions: new Dictionary<string, object?>
            {
                ["code"] = "operation_storage_unavailable"
            });
        }
    }
}
