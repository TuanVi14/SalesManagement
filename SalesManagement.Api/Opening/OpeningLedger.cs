using Microsoft.EntityFrameworkCore;
using SalesManagement.Contracts.Opening;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Api.Opening;

public sealed partial class OpeningService
{
    private async Task PostLinesAsync(OpeningBatch batch, IReadOnlyList<OpeningLine> lines, long actorId, DateTime now,
        CancellationToken ct)
    {
        var productIds = lines.Select(x => x.ProductId).OfType<long>().Distinct().ToArray();
        var warehouseIds = lines.Select(x => x.WarehouseId).OfType<long>().Distinct().ToArray();
        var accountIds = lines.Select(x => x.CashAccountId).OfType<long>().Distinct().ToArray();
        var stock = await db.StockBalances.Where(x => x.StoreId == batch.StoreId && productIds.Contains(x.ProductId)
            && warehouseIds.Contains(x.WarehouseId)).ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), ct);
        var cash = await db.CashBalances.Where(x => accountIds.Contains(x.CashAccountId)).ToDictionaryAsync(x => x.CashAccountId, ct);
        var debt = new Dictionary<long, DebtItem>();

        foreach (var line in lines)
        {
            switch ((OpeningKind)line.Kind)
            {
                case OpeningKind.Stock:
                    var stockKey = (line.WarehouseId!.Value, line.ProductId!.Value);
                    if (!stock.TryGetValue(stockKey, out var stockBalance))
                    {
                        stockBalance = new StockBalance { StoreId = batch.StoreId, WarehouseId = stockKey.Item1, ProductId = stockKey.Item2 };
                        db.StockBalances.Add(stockBalance);
                    }
                    stockBalance.QuantityBase = line.QuantityBase!.Value;
                    stockBalance.ValueVnd = line.ValueVnd;
                    stockBalance.LastBusinessDate = batch.BusinessDate;
                    break;

                case OpeningKind.Receivable:
                case OpeningKind.Payable:
                    var debtItem = new DebtItem
                    {
                        StoreId = batch.StoreId, PartnerId = line.PartnerId!.Value, Direction = DebtDirection((OpeningKind)line.Kind),
                        SourceOpeningLineId = line.Id, IssueDate = batch.BusinessDate, DueDate = line.DueDate,
                        OriginalAmount = line.ValueVnd, OutstandingAmount = line.ValueVnd, LastBusinessDate = batch.BusinessDate
                    };
                    debt.Add(line.Id, debtItem);
                    db.DebtItems.Add(debtItem);
                    break;

                case OpeningKind.Cash:
                    if (!cash.TryGetValue(line.CashAccountId!.Value, out var cashBalance))
                    {
                        cashBalance = new CashBalance { CashAccountId = line.CashAccountId.Value };
                        db.CashBalances.Add(cashBalance);
                    }
                    cashBalance.BalanceVnd = line.ValueVnd;
                    cashBalance.LastBusinessDate = batch.BusinessDate;
                    break;
            }
        }
        await db.SaveChangesAsync(ct);

        foreach (var line in lines)
        {
            switch ((OpeningKind)line.Kind)
            {
                case OpeningKind.Stock when line.QuantityBase > 0:
                    db.StockMovements.Add(new StockMovement
                    {
                        StoreId = batch.StoreId, WarehouseId = line.WarehouseId!.Value, ProductId = line.ProductId!.Value,
                        BusinessDate = batch.BusinessDate, PostedAtUtc = now, UserId = actorId, OpeningLineId = line.Id,
                        MovementType = 1, QuantityDelta = line.QuantityBase.Value, ValueDelta = line.ValueVnd,
                        CostUnitSnapshot = UnitCost(line.ValueVnd, line.QuantityBase.Value)
                    });
                    break;

                case OpeningKind.Receivable or OpeningKind.Payable when line.ValueVnd > 0:
                    db.DebtMovements.Add(new DebtMovement
                    {
                        StoreId = batch.StoreId, DebtItemId = debt[line.Id].Id, BusinessDate = batch.BusinessDate,
                        PostedAtUtc = now, UserId = actorId, SourceOpeningLineId = line.Id, MovementType = 1,
                        AmountDelta = line.ValueVnd
                    });
                    break;

                case OpeningKind.Cash when line.ValueVnd > 0:
                    db.CashMovements.Add(new CashMovement
                    {
                        StoreId = batch.StoreId, CashAccountId = line.CashAccountId!.Value, BusinessDate = batch.BusinessDate,
                        PostedAtUtc = now, UserId = actorId, OpeningLineId = line.Id, AmountDelta = line.ValueVnd
                    });
                    break;
            }
        }
    }

    public async Task<OpeningReconciliationResponse> ReconcileAsync(long id, CancellationToken ct)
    {
        var storeId = await RequireStoreAsync(ct);
        var batch = await FindBatchAsync(storeId, id, ct);
        if (batch.Status != Posted)
            throw new OperationFailure(409, "opening_batch_not_posted");
        var lines = await LoadLinesAsync(storeId, id, ct);
        var openingIds = lines.Select(x => x.Id).ToArray();
        var productIds = lines.Select(x => x.ProductId).OfType<long>().Distinct().ToArray();
        var warehouseIds = lines.Select(x => x.WarehouseId).OfType<long>().Distinct().ToArray();
        var accountIds = lines.Select(x => x.CashAccountId).OfType<long>().Distinct().ToArray();

        var stockRows = await db.StockReconciliationRows.AsNoTracking().Where(x => x.StoreId == storeId &&
            productIds.Contains(x.ProductId) && warehouseIds.Contains(x.WarehouseId)).ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), ct);
        var cashRows = await db.CashReconciliationRows.AsNoTracking().Where(x => accountIds.Contains(x.CashAccountId))
            .ToDictionaryAsync(x => x.CashAccountId, ct);
        var debtRows = await (from item in db.DebtItems
                              join row in db.DebtReconciliationRows on item.Id equals row.DebtItemId
                              where item.StoreId == storeId && item.SourceOpeningLineId != null && openingIds.Contains(item.SourceOpeningLineId.Value)
                              select new { item.SourceOpeningLineId, item.OriginalAmount, row }).ToDictionaryAsync(x => x.SourceOpeningLineId!.Value, ct);

        var stockSources = await db.StockMovements.AsNoTracking().Where(x => x.StoreId == storeId &&
            x.OpeningLineId != null && openingIds.Contains(x.OpeningLineId.Value)).ToDictionaryAsync(x => x.OpeningLineId!.Value, ct);
        var debtSources = await db.DebtMovements.AsNoTracking().Where(x => x.StoreId == storeId &&
            x.SourceOpeningLineId != null && openingIds.Contains(x.SourceOpeningLineId.Value)).ToDictionaryAsync(x => x.SourceOpeningLineId!.Value, ct);
        var cashSources = await db.CashMovements.AsNoTracking().Where(x => x.StoreId == storeId &&
            x.OpeningLineId != null && openingIds.Contains(x.OpeningLineId.Value)).ToDictionaryAsync(x => x.OpeningLineId!.Value, ct);

        var hasAudit = await db.AuditLogs.AnyAsync(x => x.StoreId == storeId && x.Action == "OpeningPosted" &&
            x.EntityType == "OpeningBatch" && x.EntityId == batch.Id && x.UserId == batch.PostedByUserId, ct);
        var rows = new List<OpeningReconciliationLine>(lines.Count);
        foreach (var line in lines)
        {
            var expected = ToResponse(line);
            switch (expected.Kind)
            {
                case OpeningKind.Stock:
                    stockRows.TryGetValue((line.WarehouseId!.Value, line.ProductId!.Value), out var stock);
                    stockSources.TryGetValue(line.Id, out var stockSource);
                    rows.Add(new OpeningReconciliationLine(expected, stockSource?.QuantityDelta ?? 0, stockSource?.ValueDelta ?? 0,
                        stock?.LedgerQuantity ?? 0, stock?.LedgerValue ?? 0, stock?.QuantityBase ?? 0, stock?.ValueVnd ?? 0,
                        stock is { QuantityDifference: 0, ValueDifference: 0 } &&
                        (line.QuantityBase == 0 ? stockSource is null : stockSource is not null &&
                            stockSource.QuantityDelta == line.QuantityBase && stockSource.ValueDelta == line.ValueVnd &&
                            stockSource.ProductId == line.ProductId && stockSource.WarehouseId == line.WarehouseId &&
                            stockSource.UserId == batch.PostedByUserId && stockSource.BusinessDate == batch.BusinessDate)));
                    break;
                case OpeningKind.Receivable:
                case OpeningKind.Payable:
                    debtRows.TryGetValue(line.Id, out var debt);
                    debtSources.TryGetValue(line.Id, out var debtSource);
                    rows.Add(new OpeningReconciliationLine(expected, 0, debtSource?.AmountDelta ?? 0,
                        0, debt?.row.LedgerAmount ?? 0, 0, debt?.row.OutstandingAmount ?? 0,
                        debt is not null && debt.row.Difference == 0 && debt.OriginalAmount == line.ValueVnd &&
                        debt.row.Direction == DebtDirection(expected.Kind) && debt.row.PartnerId == line.PartnerId &&
                        (line.ValueVnd == 0 ? debtSource is null : debtSource is not null &&
                            debtSource.AmountDelta == line.ValueVnd && debtSource.DebtItemId == debt.row.DebtItemId &&
                            debtSource.UserId == batch.PostedByUserId && debtSource.BusinessDate == batch.BusinessDate)));
                    break;
                case OpeningKind.Cash:
                    cashRows.TryGetValue(line.CashAccountId!.Value, out var cash);
                    cashSources.TryGetValue(line.Id, out var cashSource);
                    rows.Add(new OpeningReconciliationLine(expected, 0, cashSource?.AmountDelta ?? 0,
                        0, cash?.LedgerAmount ?? 0, 0, cash?.BalanceVnd ?? 0,
                        cash is { Difference: 0 } &&
                        (line.ValueVnd == 0 ? cashSource is null : cashSource is not null &&
                            cashSource.AmountDelta == line.ValueVnd && cashSource.CashAccountId == line.CashAccountId &&
                            cashSource.UserId == batch.PostedByUserId && cashSource.BusinessDate == batch.BusinessDate)));
                    break;
            }
        }
        return new OpeningReconciliationResponse(id, hasAudit && rows.Count != 0 && rows.All(x => x.Matches), rows);
    }
}
