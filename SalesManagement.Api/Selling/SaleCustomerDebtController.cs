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
[Route("api/v1/documents/sale-customer-debt")]
public sealed class SaleCustomerDebtController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    private const short ReceivableDirection = 1;

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] long partnerId, CancellationToken ct)
    {
        try
        {
            var store = await AdministrationStore.FindAsync(db, ct);
            if (store is null)
                return Problem(statusCode: 503, extensions: new Dictionary<string, object?> { ["code"] = "single_store_required" });

            var outstanding = await db.Partners.AsNoTracking()
                .Where(partner => partner.StoreId == store.Id && partner.Id == partnerId && partner.IsActive && partner.IsCustomer)
                .Select(partner => (decimal?)db.DebtItems.Where(debt => debt.StoreId == partner.StoreId &&
                    debt.PartnerId == partner.Id && debt.Direction == ReceivableDirection).Sum(debt => debt.OutstandingAmount))
                .SingleOrDefaultAsync(ct);
            if (outstanding is null)
            {
                return Problem(statusCode: 422, extensions: new Dictionary<string, object?>
                {
                    ["code"] = "invalid_sale_customer",
                    ["fieldErrors"] = new Dictionary<string, string[]> { ["partnerId"] = ["invalid_sale_customer"] }
                });
            }

            return Ok(new SaleCustomerDebtResponse(partnerId, outstanding.Value, clock.GetUtcNow()));
        }
        catch (Exception error) when (CatalogService.UnderlyingSqlError(error) is not null)
        {
            return Problem(statusCode: 503,
                extensions: new Dictionary<string, object?> { ["code"] = "operation_storage_unavailable" });
        }
    }
}
