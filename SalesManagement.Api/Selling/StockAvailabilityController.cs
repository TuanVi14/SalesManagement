using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Catalog;
using SalesManagement.Contracts.Selling;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Selling;

[ApiController]
[Authorize(Policy = "SalePost")]
[Route("api/v1/stock/availability")]
public sealed class StockAvailabilityController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] long warehouseId, [FromQuery] long productId, CancellationToken ct)
    {
        try
        {
            var store = await AdministrationStore.FindAsync(db, ct);
            if (store is null)
                return Failure(503, "single_store_required");

            if (!await db.Warehouses.AnyAsync(x => x.StoreId == store.Id && x.Id == warehouseId && x.IsActive, ct))
                return Failure(422, "invalid_sale_warehouse", "warehouseId");

            if (!await db.Products.AnyAsync(x => x.StoreId == store.Id && x.Id == productId && x.IsActive, ct))
                return Failure(422, "invalid_sale_product", "productId");

            var quantity = await db.StockBalances.Where(x => x.StoreId == store.Id && x.WarehouseId == warehouseId &&
                x.ProductId == productId).Select(x => (decimal?)x.QuantityBase).SingleOrDefaultAsync(ct);
            return Ok(new StockAvailabilityResponse(warehouseId, productId, quantity ?? 0m, clock.GetUtcNow()));
        }
        catch (Exception error) when (CatalogService.UnderlyingSqlError(error) is not null)
        {
            return Failure(503, "operation_storage_unavailable");
        }
    }

    private ObjectResult Failure(int status, string code, string? field = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (field is not null)
            extensions["fieldErrors"] = new Dictionary<string, string[]> { [field] = [code] };
        return Problem(statusCode: status, extensions: extensions);
    }
}
