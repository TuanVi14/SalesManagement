using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Authentication;
using SalesManagement.Api.Catalog;
using SalesManagement.Contracts.Catalog;

namespace SalesManagement.Api.Controllers.Catalog;

[ApiController]
[Route("api/v1")]
public sealed class CatalogController(CatalogService catalog) : ControllerBase
{
    private const string ItemRoute = "{resource:regex(^(units|product-groups|partner-groups|warehouses|cash-accounts)$)}";

    [HttpGet(ItemRoute)]
    [Authorize(Policy = "CatalogRead")]
    public Task<IActionResult> ListItems(string resource, [FromQuery] CatalogQuery filter, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.ListItemsAsync(resource.ToLowerInvariant(), filter, ct)));

    [HttpGet(ItemRoute + "/{id:long}")]
    [Authorize(Policy = "CatalogRead")]
    public Task<IActionResult> GetItem(string resource, long id, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.GetItemAsync(resource.ToLowerInvariant(), id, ct)));

    [HttpPost(ItemRoute)]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> CreateItem(string resource, CatalogItemRequest request, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var item = await catalog.SaveItemAsync(resource.ToLowerInvariant(), null, request, ActorId, ct);
            return CreatedAtAction(nameof(GetItem), new { resource, id = item.Id }, item);
        });

    [HttpPatch(ItemRoute + "/{id:long}")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> UpdateItem(string resource, long id, CatalogItemRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.SaveItemAsync(resource.ToLowerInvariant(), id, request, ActorId, ct)));

    [HttpPatch(ItemRoute + "/{id:long}/status")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> SetItemStatus(string resource, long id, CatalogStatusRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.SetItemStatusAsync(resource.ToLowerInvariant(), id, request, ActorId, ct)));

    [HttpGet("products")]
    [Authorize(Policy = "CatalogRead")]
    public Task<IActionResult> ListProducts([FromQuery] CatalogQuery filter, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.ListProductsAsync(filter, CanReadCost, ct)));

    [HttpGet("products/{id:long}")]
    [Authorize(Policy = "CatalogRead")]
    public Task<IActionResult> GetProduct(long id, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.GetProductAsync(id, CanReadCost, ct)));

    [HttpPost("products")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> CreateProduct(ProductRequest request, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var product = await catalog.SaveProductAsync(null, request, ActorId, CanReadCost, ct);
            return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, product);
        });

    [HttpPatch("products/{id:long}")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> UpdateProduct(long id, ProductRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.SaveProductAsync(id, request, ActorId, CanReadCost, ct)));

    [HttpPatch("products/{id:long}/status")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> SetProductStatus(long id, CatalogStatusRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.SetProductStatusAsync(id, request, ActorId, CanReadCost, ct)));

    [HttpGet("partners")]
    [Authorize(Policy = "CatalogRead")]
    public Task<IActionResult> ListPartners([FromQuery] CatalogQuery filter, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.ListPartnersAsync(filter, ct)));

    [HttpGet("partners/{id:long}")]
    [Authorize(Policy = "CatalogRead")]
    public Task<IActionResult> GetPartner(long id, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.GetPartnerAsync(id, ct)));

    [HttpPost("partners")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> CreatePartner(PartnerRequest request, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var partner = await catalog.SavePartnerAsync(null, request, ActorId, ct);
            return CreatedAtAction(nameof(GetPartner), new { id = partner.Id }, partner);
        });

    [HttpPatch("partners/{id:long}")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> UpdatePartner(long id, PartnerRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.SavePartnerAsync(id, request, ActorId, ct)));

    [HttpPatch("partners/{id:long}/status")]
    [Authorize(Policy = "CatalogWrite")]
    public Task<IActionResult> SetPartnerStatus(long id, CatalogStatusRequest request, CancellationToken ct) =>
        ExecuteAsync(async () => Ok(await catalog.SetPartnerStatusAsync(id, request, ActorId, ct)));

    private bool CanReadCost => User.HasClaim(AccessTokens.PermissionClaim, "CostRead");

    private long ActorId => long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
        CultureInfo.InvariantCulture, out var id) ? id : throw new CatalogFailure(401, "invalid_session");

    private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (CatalogFailure error)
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
                ["code"] = "catalog_storage_unavailable"
            });
        }
    }
}
