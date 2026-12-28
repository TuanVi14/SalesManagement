using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Returning;

internal static class ReturnLedger
{
    internal static async Task ApplyStockAsync(AppDbContext db, Document document, IReadOnlyList<DocumentLine> lines,
        bool sale, long actorId, DateTime utc, CancellationToken ct)
    {
        var warehouses = lines.Select(x => x.WarehouseId).Distinct().ToArray();
        var products = lines.Select(x => x.ProductId).Distinct().ToArray();
        var stocks = await db.StockBalances.Where(x => x.StoreId == document.StoreId &&
            warehouses.Contains(x.WarehouseId) && products.Contains(x.ProductId))
            .OrderBy(x => x.WarehouseId).ThenBy(x => x.ProductId)
            .ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), ct);

        foreach (var group in lines.GroupBy(x => (x.WarehouseId, x.ProductId))
            .OrderBy(x => x.Key.WarehouseId).ThenBy(x => x.Key.ProductId))
        {
            var quantity = group.Sum(x => x.QuantityBase);
            if (!stocks.TryGetValue(group.Key, out var stock))
            {
                if (!sale)
                    throw new OperationFailure(409, "return_stock_insufficient", "lines");
                stock = new StockBalance
                {
                    StoreId = document.StoreId, WarehouseId = group.Key.WarehouseId, ProductId = group.Key.ProductId
                };
                db.StockBalances.Add(stock);
            }
            if (stock.LastBusinessDate > document.BusinessDate)
                throw new OperationFailure(409, "return_stock_business_date_conflict", "businessDate");

            if (sale)
            {
                stock.QuantityBase += quantity;
                stock.ValueVnd += group.Sum(line => line.CostAmount!.Value);
                if (!QuantityConversion.FitsCatalogDecimal(stock.QuantityBase) || stock.ValueVnd > ReturnAmounts.MaxVnd)
                    throw new OperationFailure(409, "return_stock_out_of_range", "lines");
            }
            else
            {
                if (quantity > stock.QuantityBase)
                    throw new OperationFailure(409, "return_stock_insufficient", "lines");
                var cost = quantity == stock.QuantityBase ? stock.ValueVnd :
                    ReturnAmounts.Proportional(stock.ValueVnd, quantity, stock.QuantityBase);
                ReturnAmounts.AllocateStockCost(group.ToArray(), cost, quantity);
                stock.QuantityBase -= quantity;
                stock.ValueVnd -= cost;
            }

            stock.LastBusinessDate = document.BusinessDate;
            foreach (var line in group)
            {
                var cost = line.CostAmount!.Value;
                line.CostUnitSnapshot = ReturnAmounts.UnitCost(cost, line.QuantityBase);
                db.StockMovements.Add(new StockMovement
                {
                    StoreId = document.StoreId, WarehouseId = line.WarehouseId, ProductId = line.ProductId,
                    DocumentLineId = line.Id, BusinessDate = document.BusinessDate, PostedAtUtc = utc, UserId = actorId,
                    MovementType = sale ? (short)4 : (short)5, QuantityDelta = sale ? line.QuantityBase : -line.QuantityBase,
                    ValueDelta = sale ? cost : -cost, CostUnitSnapshot = line.CostUnitSnapshot
                });
            }
        }
    }

    internal static async Task<(decimal DebtReduction, Payment? Payment)> ApplySettlementAsync(AppDbContext db,
        Document document, Document original, bool sale, long? cashAccountId, decimal? confirmedRefundAmount, bool canRefund,
        long actorId, DateTime utc, CancellationToken ct)
    {
        var debtDirection = sale ? (short)1 : (short)2;
        var debt = await db.DebtItems.SingleOrDefaultAsync(x => x.StoreId == document.StoreId &&
            x.Direction == debtDirection && x.SourceDocumentId == document.OriginalDocumentId, ct);
        if ((debt?.OriginalAmount ?? 0) != original.Total - original.PaidAtPosting)
            throw new OperationFailure(409, "return_original_debt_mismatch");
        var reduction = Math.Min(debt?.OutstandingAmount ?? 0, document.Total);
        var refund = document.Total - reduction;
        if (refund > 0 && !canRefund)
            throw new OperationFailure(403, "return_refund_forbidden");
        if (refund != confirmedRefundAmount.GetValueOrDefault())
            throw new OperationFailure(409, "return_refund_confirmation_required", "confirmedRefundAmount");

        if (debt is not null && reduction > 0)
        {
            if (debt.LastBusinessDate > document.BusinessDate)
                throw new OperationFailure(409, "return_debt_business_date_conflict", "businessDate");
            debt.OutstandingAmount -= reduction;
            debt.LastBusinessDate = document.BusinessDate;
            db.DebtMovements.Add(new DebtMovement
            {
                StoreId = document.StoreId, DebtItemId = debt.Id, SourceDocumentId = document.Id, MovementType = 4,
                BusinessDate = document.BusinessDate, PostedAtUtc = utc, UserId = actorId, AmountDelta = -reduction
            });
        }

        document.PaidAtPosting = refund;
        if (refund == 0)
            return (reduction, null);

        if (cashAccountId is null || !await db.CashAccounts.AnyAsync(x => x.StoreId == document.StoreId &&
            x.Id == cashAccountId && x.IsActive, ct))
            throw new OperationFailure(422, "return_cash_account_required", "cashAccountId");
        var balance = await db.CashBalances.SingleOrDefaultAsync(x => x.CashAccountId == cashAccountId, ct);
        if (balance?.LastBusinessDate > document.BusinessDate)
            throw new OperationFailure(409, "return_cash_business_date_conflict", "businessDate");
        if (sale && (balance is null || balance.BalanceVnd < refund))
            throw new OperationFailure(409, "return_cash_insufficient", "cashAccountId");
        if (balance is null)
        {
            balance = new CashBalance { CashAccountId = cashAccountId.Value };
            db.CashBalances.Add(balance);
        }

        var delta = sale ? -refund : refund;
        if (balance.BalanceVnd + delta > ReturnAmounts.MaxVnd)
            throw new OperationFailure(409, "return_cash_out_of_range", "cashAccountId");
        balance.BalanceVnd += delta;
        balance.LastBusinessDate = document.BusinessDate;
        var payment = new Payment
        {
            StoreId = document.StoreId, SourceDocumentId = document.Id, PartnerId = document.PartnerId,
            CashAccountId = cashAccountId.Value, BusinessDate = document.BusinessDate, Amount = refund,
            Number = await ReserveNumberAsync(db, document, sale ? (short)6 : (short)5, sale ? "PC" : "PT", ct),
            Status = 1, Direction = sale ? (short)2 : (short)1, Purpose = sale ? (short)7 : (short)8,
            CreatedAtUtc = utc, CreatedByUserId = actorId, PostedAtUtc = utc, PostedByUserId = actorId
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);
        db.CashMovements.Add(new CashMovement
        {
            StoreId = document.StoreId, CashAccountId = cashAccountId.Value, PaymentId = payment.Id,
            BusinessDate = document.BusinessDate, PostedAtUtc = utc, UserId = actorId, AmountDelta = delta
        });
        return (reduction, payment);
    }

    internal static async Task<string> ReserveNumberAsync(AppDbContext db, Document document, short type, string prefix,
        CancellationToken ct)
    {
        var year = (short)document.BusinessDate.Year;
        var counter = await db.DocumentCounters.FindAsync([document.StoreId, type, year], ct);
        if (counter is null)
        {
            counter = new DocumentCounter { StoreId = document.StoreId, DocType = type, BusinessYear = year };
            db.DocumentCounters.Add(counter);
        }
        var next = counter.NextNumber;
        if (next == long.MaxValue)
            throw new OperationFailure(409, "return_number_exhausted", "businessDate");
        counter.NextNumber++;
        return FormattableString.Invariant($"{prefix}-{year:D4}-{next:D6}");
    }
}
