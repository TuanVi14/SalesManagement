using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Opening;
using SalesManagement.Api.Selling;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Contracts.Selling;

namespace SalesManagement.Api.Purchasing;

[ApiController]
[Route("api/v1/documents")]
[Authorize]
public sealed class PurchasesController(PurchasingService purchases, SalesService sales, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List(
        [FromQuery, StringLength(20)] string? docType,
        [FromQuery, StringLength(250)] string? search,
        [FromQuery, Range(0, 3)] short? status,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] long? partnerId,
        [FromQuery, Range(1, 1_000_000)] int page = 1,
        [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async () =>
        {
            var sale = IsExplicitSale(docType);
            if (!await CanAccessAsync(sale))
                return Forbid();
            if (sale)
                return Ok(await sales.ListAsync(page, pageSize, search, status, fromDate, toDate, partnerId, ct));
            if (!PurchasingService.IsPurchaseType(docType))
                throw new OperationFailure(422, "invalid_purchase_document_type", "docType");
            return Ok(await purchases.ListAsync(page, pageSize, search, status, fromDate, toDate, partnerId, ct));
        });

    [HttpGet("{id:long}")]
    public Task<IActionResult> Get(long id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var sale = await sales.IsSaleDocumentAsync(id, ct);
            if (!await CanAccessAsync(sale))
                return Forbid();
            return sale
                ? Ok(await sales.GetAsync(id, ct, await CanReadCostAsync()))
                : Ok(await purchases.GetAsync(id, ct));
        });

    [HttpPost]
    [RequestSizeLimit(500_000)]
    public Task<IActionResult> Create(SaleDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var sale = IsExplicitSale(input.DocType);
            if (!await CanAccessAsync(sale))
                return Forbid();
            if (sale)
            {
                var created = await sales.CreateAsync(input, ActorId, ct);
                return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
            }
            var purchase = await purchases.CreateAsync(AsPurchase(input), ActorId, ct);
            return CreatedAtAction(nameof(Get), new { id = purchase.Id }, purchase);
        });

    [HttpPatch("{id:long}")]
    [RequestSizeLimit(500_000)]
    public Task<IActionResult> Update(long id, SaleDraftRequest input, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var sale = await sales.IsSaleDocumentAsync(id, ct);
            if (!await CanAccessAsync(sale))
                return Forbid();
            return sale
                ? Ok(await sales.UpdateAsync(id, input, ActorId, ct))
                : Ok(await purchases.UpdateAsync(id, AsPurchase(input), ActorId, ct));
        });

    [HttpPost("{id:long}/post")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Post(long id, PostPurchaseRequest input, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var sale = await sales.IsSaleDocumentAsync(id, ct);
            if (!await CanAccessAsync(sale))
                return Forbid();
            return sale
                ? Ok(await sales.PostAsync(id, new PostSaleRequest(input.ExpectedVersion), ActorId, IdempotencyKey, ct,
                    await CanReadCostAsync()))
                : Ok(await purchases.PostAsync(id, input, ActorId, IdempotencyKey, ct));
        });

    private async Task<bool> CanAccessAsync(bool sale) =>
        (await authorization.AuthorizeAsync(User, sale ? "SalePost" : "PurchasePost")).Succeeded;

    private async Task<bool> CanReadCostAsync() =>
        (await authorization.AuthorizeAsync(User, "CostRead")).Succeeded;

    private static bool IsExplicitSale(string? docType) =>
        !string.IsNullOrWhiteSpace(docType) && SalesService.IsSaleType(docType);

    private static PurchaseDraftRequest AsPurchase(SaleDraftRequest input) =>
        new(input.PartnerId.GetValueOrDefault(), input.BusinessDate, input.DueDate, input.Note, input.DiscountAmount,
            input.DiscountPercent, input.PaidAmount, input.CashAccountId,
            input.Lines?.Select(line => line is null ? null! : new PurchaseLineRequest(line.ProductId, line.WarehouseId, line.UnitId,
                line.Quantity, line.UnitPrice, line.IsPromotion)).ToArray()!, input.ExpectedVersion, input.DocType);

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
