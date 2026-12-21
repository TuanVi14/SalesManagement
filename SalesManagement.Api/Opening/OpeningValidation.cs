using Microsoft.EntityFrameworkCore;
using SalesManagement.Contracts.Opening;
using SalesManagement.Core.Domain.Catalog;

namespace SalesManagement.Api.Opening;

public sealed partial class OpeningService
{
    private const decimal MaxVnd = 9999999999999999999m;

    private async Task<IReadOnlyList<OpeningPreviewLine>> ValidateAsync(long storeId, DateOnly businessDate,
        IReadOnlyList<OpeningLineRequest> requested, CancellationToken ct)
    {
        var productIds = Keys(requested, x => x.ProductId);
        var warehouseIds = Keys(requested, x => x.WarehouseId);
        var unitIds = Keys(requested, x => x.UnitId);
        var partnerIds = Keys(requested, x => x.PartnerId);
        var accountIds = Keys(requested, x => x.CashAccountId);
        var products = await db.Products.AsNoTracking().Where(x =>
            x.StoreId == storeId && x.IsActive && productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var warehouses = (await db.Warehouses.AsNoTracking().Where(x =>
            x.StoreId == storeId && x.IsActive && warehouseIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var units = (await db.Units.AsNoTracking().Where(x => x.IsActive && unitIds.Contains(x.Id))
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var factors = await db.ProductUnits.AsNoTracking().Where(x => x.StoreId == storeId && x.IsActive &&
            productIds.Contains(x.ProductId) && unitIds.Contains(x.UnitId)).ToDictionaryAsync(x => (x.ProductId, x.UnitId),
            x => x.FactorToBase, ct);
        var partners = await db.Partners.AsNoTracking().Where(x =>
            x.StoreId == storeId && x.IsActive && partnerIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var accounts = (await db.CashAccounts.AsNoTracking().Where(x =>
            x.StoreId == storeId && x.IsActive && accountIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct)).ToHashSet();

        var usedStock = (await db.StockBalances.AsNoTracking().Where(x => x.StoreId == storeId &&
            warehouseIds.Contains(x.WarehouseId) && productIds.Contains(x.ProductId) &&
            (x.LastBusinessDate != null || x.QuantityBase != 0 || x.ValueVnd != 0))
            .Select(x => new { x.WarehouseId, x.ProductId }).ToListAsync(ct))
            .Select(x => (x.WarehouseId, x.ProductId)).ToHashSet();
        var documentStock = await (from line in db.DocumentLines.AsNoTracking()
                                   join document in db.Documents.AsNoTracking() on line.DocumentId equals document.Id
                                   where line.StoreId == storeId && (document.Status == 1 || document.Status == 3) &&
                                       warehouseIds.Contains(line.WarehouseId) && productIds.Contains(line.ProductId)
                                   select new { line.WarehouseId, line.ProductId }).Distinct().ToListAsync(ct);
        usedStock.UnionWith(documentStock.Select(x => (x.WarehouseId, x.ProductId)));
        var stockMovements = await db.StockMovements.AsNoTracking().Where(x => x.StoreId == storeId &&
            warehouseIds.Contains(x.WarehouseId) && productIds.Contains(x.ProductId))
            .Select(x => new { x.WarehouseId, x.ProductId }).Distinct().ToListAsync(ct);
        usedStock.UnionWith(stockMovements.Select(x => (x.WarehouseId, x.ProductId)));
        var postedOpenings = await (from line in db.OpeningLines.AsNoTracking()
            join batch in db.OpeningBatches.AsNoTracking() on line.BatchId equals batch.Id
            where line.StoreId == storeId && batch.Status == 1
            select new { line.Kind, line.WarehouseId, line.ProductId, line.PartnerId, line.CashAccountId })
            .ToListAsync(ct);
        usedStock.UnionWith(postedOpenings.Where(x => x.Kind == 1 && x.WarehouseId.HasValue && x.ProductId.HasValue)
            .Select(x => (x.WarehouseId!.Value, x.ProductId!.Value)));
        var usedDebt = (await db.DebtItems.AsNoTracking().Where(x => x.StoreId == storeId && partnerIds.Contains(x.PartnerId))
            .Select(x => new { x.PartnerId, x.Direction }).Distinct().ToListAsync(ct))
            .Select(x => (x.PartnerId, x.Direction)).ToHashSet();
        var debtDocuments = await db.Documents.AsNoTracking().Where(x => x.StoreId == storeId &&
            (x.Status == 1 || x.Status == 3) && x.PartnerId != null && partnerIds.Contains(x.PartnerId.Value))
            .Select(x => new { x.PartnerId, x.DocType }).Distinct().ToListAsync(ct);
        usedDebt.UnionWith(debtDocuments.Select(x => (x.PartnerId!.Value, (short)(x.DocType is 1 or 3 ? 1 : 2))));
        usedDebt.UnionWith(postedOpenings.Where(x => x.Kind is 2 or 3 && x.PartnerId.HasValue)
            .Select(x => (x.PartnerId!.Value, (short)(x.Kind == 2 ? 1 : 2))));
        var usedCash = (await db.CashBalances.AsNoTracking().Where(x => accountIds.Contains(x.CashAccountId) &&
            (x.LastBusinessDate != null || x.BalanceVnd != 0)).Select(x => x.CashAccountId).ToListAsync(ct)).ToHashSet();
        var payments = await db.Payments.AsNoTracking().Where(x => x.StoreId == storeId &&
            (x.Status == 1 || x.Status == 3) && accountIds.Contains(x.CashAccountId))
            .Select(x => x.CashAccountId).Distinct().ToListAsync(ct);
        usedCash.UnionWith(payments);
        usedCash.UnionWith(await db.CashMovements.AsNoTracking().Where(x => x.StoreId == storeId &&
            accountIds.Contains(x.CashAccountId)).Select(x => x.CashAccountId).Distinct().ToListAsync(ct));
        usedCash.UnionWith(postedOpenings.Where(x => x.Kind == 4 && x.CashAccountId.HasValue)
            .Select(x => x.CashAccountId!.Value));

        var stockKeys = new HashSet<(long WarehouseId, long ProductId)>();
        var cashKeys = new HashSet<long>();
        var sources = new Dictionary<OpeningKind, HashSet<string>>();
        var results = new List<OpeningPreviewLine>(requested.Count);
        for (var index = 0; index < requested.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var input = requested[index];
            if (input is null)
            {
                results.Add(new OpeningPreviewLine(index + 1, null, null, null, [new("kind", "required")]));
                continue;
            }

            var errors = new List<OpeningLineError>();
            var source = Clean(input.SourceRef);
            if (source?.Length > 100)
                errors.Add(new("sourceRef", "value_too_long"));
            else if (source is not null)
            {
                if (!sources.TryGetValue(input.Kind, out var kindSources))
                    sources[input.Kind] = kindSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!kindSources.Add(source.Normalize()))
                    errors.Add(new("sourceRef", "duplicate_opening_source"));
            }

            if (input.ValueVnd < 0 || input.ValueVnd > MaxVnd || decimal.Truncate(input.ValueVnd) != input.ValueVnd)
                errors.Add(new("valueVnd", "invalid_vnd_amount"));

            decimal? factor = null;
            decimal? quantity = null;
            long? baseUnitId = null;
            switch (input.Kind)
            {
                case OpeningKind.Stock:
                    if (input.PartnerId != null || input.CashAccountId != null || input.DueDate != null)
                        errors.Add(new("kind", "opening_fields_do_not_match_kind"));
                    if (input.ProductId is not { } productId || !products.TryGetValue(productId, out var product))
                        errors.Add(new("productId", "invalid_product"));
                    else
                    {
                        baseUnitId = product.BaseUnitId;
                        if (input.UnitId is not { } unitId || !units.Contains(unitId))
                            errors.Add(new("unitId", "invalid_unit"));
                        else if (unitId == product.BaseUnitId)
                            factor = 1;
                        else if (factors.TryGetValue((product.Id, unitId), out var conversion))
                            factor = conversion;
                        else
                            errors.Add(new("unitId", "invalid_product_unit"));
                    }

                    if (input.WarehouseId is not { } warehouseId || !warehouses.Contains(warehouseId))
                        errors.Add(new("warehouseId", "invalid_warehouse"));
                    else if (input.ProductId is { } stockProduct)
                    {
                        if (!stockKeys.Add((warehouseId, stockProduct)))
                            errors.Add(new("productId", "duplicate_opening_stock"));
                        if (usedStock.Contains((warehouseId, stockProduct)))
                            errors.Add(new("productId", "opening_stock_already_in_use"));
                    }

                    if (input.QuantityEntered is not { } entered || !QuantityConversion.FitsCatalogDecimal(entered))
                        errors.Add(new("quantityEntered", "invalid_quantity"));
                    else if (entered == 0)
                    {
                        quantity = 0;
                        if (input.ValueVnd != 0)
                            errors.Add(new("valueVnd", "zero_quantity_requires_zero_value"));
                    }
                    else if (factor is { } validFactor)
                    {
                        try
                        {
                            quantity = QuantityConversion.ToBaseQuantity(entered, validFactor);
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            errors.Add(new("quantityEntered", "invalid_base_quantity"));
                        }
                    }

                    if (quantity > 0 && input.ValueVnd is >= 0 and <= MaxVnd &&
                        !QuantityConversion.FitsCatalogDecimal(UnitCost(input.ValueVnd, quantity.Value)))
                        errors.Add(new("valueVnd", "opening_stock_cost_out_of_range"));
                    break;

                case OpeningKind.Receivable:
                case OpeningKind.Payable:
                    if (HasStockFields(input) || input.CashAccountId != null)
                        errors.Add(new("kind", "opening_fields_do_not_match_kind"));
                    var receivable = input.Kind == OpeningKind.Receivable;
                    if (input.PartnerId is not { } partnerId || !partners.TryGetValue(partnerId, out var partner) ||
                        (receivable ? !partner.IsCustomer : !partner.IsSupplier))
                        errors.Add(new("partnerId", "invalid_partner_for_debt_direction"));
                    else if (usedDebt.Contains((partnerId, DebtDirection(input.Kind))))
                        errors.Add(new("partnerId", "opening_debt_already_in_use"));
                    if (input.DueDate is { } dueDate && dueDate < businessDate)
                        errors.Add(new("dueDate", "opening_due_date_before_business_date"));
                    break;

                case OpeningKind.Cash:
                    if (HasStockFields(input) || input.PartnerId != null || input.DueDate != null)
                        errors.Add(new("kind", "opening_fields_do_not_match_kind"));
                    if (input.CashAccountId is not { } accountId || !accounts.Contains(accountId))
                        errors.Add(new("cashAccountId", "invalid_cash_account"));
                    else
                    {
                        if (!cashKeys.Add(accountId))
                            errors.Add(new("cashAccountId", "duplicate_opening_cash"));
                        if (usedCash.Contains(accountId))
                            errors.Add(new("cashAccountId", "opening_cash_already_in_use"));
                    }
                    break;

                default:
                    errors.Add(new("kind", "invalid_opening_kind"));
                    break;
            }

            var normalized = errors.Count == 0 ? new OpeningLineResponse(input.Kind, input.ProductId, input.WarehouseId,
                quantity, input.PartnerId, input.CashAccountId, input.ValueVnd, input.DueDate, source) : null;
            results.Add(new OpeningPreviewLine(index + 1, input, normalized, factor, errors, BaseUnitId: baseUnitId));
        }

        return results;
    }

    private static long[] Keys(IEnumerable<OpeningLineRequest> lines, Func<OpeningLineRequest, long?> selector) =>
        lines.Where(x => x is not null).Select(selector).OfType<long>().Distinct().ToArray();

    private static bool HasStockFields(OpeningLineRequest line) =>
        line.ProductId != null || line.WarehouseId != null || line.UnitId != null || line.QuantityEntered != null;

    private static short DebtDirection(OpeningKind kind) => (short)(kind == OpeningKind.Receivable ? 1 : 2);

    private static decimal UnitCost(decimal value, decimal quantity) =>
        decimal.Round(value / quantity, 6, MidpointRounding.AwayFromZero);
}
