using Microsoft.EntityFrameworkCore;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Api.Catalog;

public sealed partial class CatalogService
{
    public async Task<PagedResult<ProductResponse>> ListProductsAsync(CatalogQuery filter, bool canReadCost, CancellationToken ct)
    {
        var store = await RequireStoreAsync(ct);
        var products = db.Products.AsNoTracking().Where(x => x.StoreId == store.Id);
        if (Clean(filter.Search) is { } search)
            products = products.Where(x => EF.Functions.Collate(x.Code, SearchCollation).Contains(search) ||
                EF.Functions.Collate(x.Name, SearchCollation).Contains(search) ||
                db.ProductUnits.Any(unit => unit.ProductId == x.Id && unit.StoreId == store.Id &&
                    unit.Barcode != null && unit.Barcode.Contains(search)));
        if (filter.GroupId is { } groupId)
            products = products.Where(x => x.GroupId == groupId);
        if (filter.IsActive is { } active)
            products = products.Where(x => x.IsActive == active);
        if (Clean(filter.Type) is { } type)
            products = products.Where(x => x.Type == type);
        var count = await products.LongCountAsync(ct);
        var page = ApplyPage(products, filter, x => x.Id, x => x.Code, x => x.Name);
        return new PagedResult<ProductResponse>(await Products(page, canReadCost).ToListAsync(ct),
            filter.Page, filter.PageSize, count);
    }

    public async Task<ProductResponse> GetProductAsync(long id, bool canReadCost, CancellationToken ct) =>
        await ReadProductAsync((await RequireStoreAsync(ct)).Id, id, canReadCost, ct);

    public Task<ProductResponse> SaveProductAsync(long? id, ProductRequest request, long userId, bool canReadCost, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var store = await RequireStoreAsync(ct);
            var products = db.Products.Where(x => x.StoreId == store.Id);
            var product = id is { } key ? await FindAsync(products, key, ct) : new Product();
            if (id.HasValue)
                CheckVersion(db.Entry(product), request.RowVersion);

            var code = Required(request.Code, 50, "code");
            var name = Required(request.Name, 250, "name");
            var type = Optional(request.Type, 100, "type");
            CheckDecimal(request.DefaultSalePrice, "defaultSalePrice");
            CheckDecimal(request.MinStockBase, "minStockBase");
            if (request.LastPurchasePrice.HasValue)
                throw canReadCost ? Invalid("lastPurchasePrice", "last_purchase_price_read_only")
                    : new CatalogFailure(403, "cost_read_required");

            await CheckCodeAsync(products, id, code, ct);
            if (request.GroupId is { } groupId && !await db.ProductGroups.AnyAsync(x =>
                x.StoreId == store.Id && x.Id == groupId && (x.IsActive || product.GroupId == groupId), ct))
                throw Invalid("groupId", "invalid_product_group");

            var existing = await db.ProductUnits.Where(x => x.StoreId == store.Id && x.ProductId == id)
                .ToDictionaryAsync(x => x.UnitId, ct);
            var requested = ValidateUnits(request);
            var unitIds = requested.Keys.ToArray();
            var units = await db.Units.AsNoTracking().Where(x => unitIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
            foreach (var unit in requested.Values)
            {
                if (!units.TryGetValue(unit.UnitId, out var definition)
                    || (!definition.IsActive && unit.IsActive &&
                        (request.IsActive || !(existing.TryGetValue(unit.UnitId, out var old) && old.IsActive))))
                    throw Invalid("units", "invalid_unit");
            }

            var barcodeValues = requested.Values.Where(x => x.Barcode is not null).Select(x => x.Barcode!).ToArray();
            if (barcodeValues.Length > 0 && await db.ProductUnits.AnyAsync(x => x.StoreId == store.Id &&
                (x.ProductId != id || !unitIds.Contains(x.UnitId)) && x.Barcode != null &&
                barcodeValues.Contains(EF.Functions.Collate(x.Barcode, SearchCollation)), ct))
                throw Conflict("duplicate_barcode", "barcode");

            if (id.HasValue && product.BaseUnitId != request.BaseUnitId &&
                (await db.DocumentLines.AnyAsync(x => x.StoreId == store.Id && x.ProductId == id, ct)
                 || await db.OpeningLines.AnyAsync(x => x.StoreId == store.Id && x.ProductId == id &&
                     db.OpeningBatches.Any(batch => batch.StoreId == x.StoreId && batch.Id == x.BatchId && batch.Status == 1), ct)
                 || await db.StockMovements.AnyAsync(x => x.StoreId == store.Id && x.ProductId == id, ct)
                 || await db.InventoryCountLines.AnyAsync(x => x.StoreId == store.Id && x.ProductId == id, ct)
                 || await db.StockBalances.AnyAsync(x => x.StoreId == store.Id && x.ProductId == id, ct)))
                throw Conflict("base_unit_in_use", "baseUnitId");

            var changedFactors = existing.Values.Where(x =>
                requested.TryGetValue(x.UnitId, out var next) && x.FactorToBase != next.FactorToBase)
                .Select(x => x.UnitId).ToArray();
            if (changedFactors.Length > 0 && await db.DocumentLines.AnyAsync(x =>
                x.StoreId == store.Id && x.ProductId == id && changedFactors.Contains(x.UnitId), ct))
                throw Conflict("conversion_in_use", "units");

            product.Code = code;
            product.Name = name;
            product.Type = type;
            product.GroupId = request.GroupId;
            product.BaseUnitId = request.BaseUnitId;
            product.DefaultSalePrice = request.DefaultSalePrice;
            product.MinStockBase = request.MinStockBase;
            product.IsActive = request.IsActive;
            Stamp(db.Entry(product), store.Id, userId, !id.HasValue);

            // Clear reassigned barcodes first so the filtered unique index also permits a swap.
            // The transaction keeps the intermediate state private to this write.
            foreach (var current in existing.Values)
            {
                if (current.Barcode is not null && requested.TryGetValue(current.UnitId, out var next) &&
                    !string.Equals(current.Barcode, next.Barcode, StringComparison.Ordinal))
                {
                    current.Barcode = null;
                    Stamp(db.Entry(current), store.Id, userId, false);
                }
            }
            await db.SaveChangesAsync(ct);

            foreach (var current in existing.Values.Where(x => !requested.ContainsKey(x.UnitId) && x.IsActive))
            {
                current.IsActive = false;
                Stamp(db.Entry(current), store.Id, userId, false);
            }
            foreach (var unit in requested.Values)
            {
                var isNew = !existing.TryGetValue(unit.UnitId, out var current);
                current ??= new ProductUnit { ProductId = product.Id, UnitId = unit.UnitId };
                if (!isNew && current.FactorToBase == unit.FactorToBase && current.Barcode == unit.Barcode &&
                    current.IsActive == unit.IsActive)
                    continue;

                current.FactorToBase = unit.FactorToBase;
                current.Barcode = unit.Barcode;
                current.IsActive = unit.IsActive;
                Stamp(db.Entry(current), store.Id, userId, isNew);
            }
            await db.SaveChangesAsync(ct);
            await AuditAsync(store.Id, userId, id.HasValue ? "CatalogUpdated" : "CatalogCreated", "products", product.Id, ct);
            return await ReadProductAsync(store.Id, product.Id, canReadCost, ct);
        }, ct);

    public Task<ProductResponse> SetProductStatusAsync(long id, CatalogStatusRequest request, long userId, bool canReadCost, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var store = await RequireStoreAsync(ct);
            var product = await FindAsync(db.Products.Where(x => x.StoreId == store.Id), id, ct);
            CheckVersion(db.Entry(product), request.RowVersion);
            if (request.IsActive)
            {
                if (!await db.Units.AnyAsync(x => x.Id == product.BaseUnitId && x.IsActive, ct))
                    throw Conflict("invalid_unit", "baseUnitId");
                if (await db.ProductUnits.AnyAsync(x => x.StoreId == store.Id && x.ProductId == id && x.IsActive &&
                    db.Units.Any(unit => unit.Id == x.UnitId && !unit.IsActive), ct))
                    throw Conflict("invalid_unit", "unitId");
            }
            product.IsActive = request.IsActive;
            Stamp(db.Entry(product), store.Id, userId, false);
            await db.SaveChangesAsync(ct);
            await AuditAsync(store.Id, userId, StatusAction(request), "products", id, ct);
            return await ReadProductAsync(store.Id, id, canReadCost, ct);
        }, ct);

    private async Task<ProductResponse> ReadProductAsync(long storeId, long id, bool canReadCost, CancellationToken ct) =>
        await Products(db.Products.AsNoTracking().Where(x => x.StoreId == storeId && x.Id == id), canReadCost)
            .SingleOrDefaultAsync(ct) ?? throw new CatalogFailure(404, "catalog_not_found");

    private IQueryable<ProductResponse> Products(IQueryable<Product> query, bool canReadCost) =>
        query.Select(x => new ProductResponse(x.Id, x.Code, x.Name, x.GroupId, x.Type, x.BaseUnitId,
            x.DefaultSalePrice, canReadCost ? x.LastPurchasePrice : null, x.MinStockBase, x.IsActive, x.RowVersion,
            db.ProductUnits.Where(u => u.ProductId == x.Id && u.StoreId == x.StoreId).OrderBy(u => u.Id)
                .Select(u => new ProductUnitRequest(u.UnitId, u.FactorToBase, u.Barcode, u.IsActive)).ToList(),
            db.ProductGroups.Where(g => g.Id == x.GroupId && g.StoreId == x.StoreId).Select(g => g.Name).FirstOrDefault(),
            db.Units.Where(u => u.Id == x.BaseUnitId).Select(u => u.Name).FirstOrDefault()));

    private static Dictionary<long, ProductUnitRequest> ValidateUnits(ProductRequest request)
    {
        if (request.Units is null || request.BaseUnitId <= 0)
            throw Invalid("baseUnitId", "invalid_unit");

        var units = new Dictionary<long, ProductUnitRequest>();
        var barcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in request.Units)
        {
            if (unit is null || unit.UnitId <= 0)
                throw Invalid("units", "invalid_unit");
            var barcode = Optional(unit.Barcode, 100, "barcode");
            CheckDecimal(unit.FactorToBase, "factorToBase");
            if (unit.FactorToBase == 0)
                throw Invalid("factorToBase", "invalid_conversion_factor");
            if (unit.UnitId == request.BaseUnitId && (unit.FactorToBase != 1 || !unit.IsActive))
                throw Invalid("units", "invalid_base_conversion");
            if (!units.TryAdd(unit.UnitId, unit with { Barcode = barcode }))
                throw Conflict("duplicate_unit", "unitId");
            if (barcode is not null && !barcodes.Add(barcode))
                throw Conflict("duplicate_barcode", "barcode");
        }

        units.TryAdd(request.BaseUnitId, new ProductUnitRequest(request.BaseUnitId, 1, null));
        return units;
    }

    private static void CheckDecimal(decimal value, string field)
    {
        if (!QuantityConversion.FitsCatalogDecimal(value))
            throw Invalid(field, "decimal_out_of_range");
    }
}
