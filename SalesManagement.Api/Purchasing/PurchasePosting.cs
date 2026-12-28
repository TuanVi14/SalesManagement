using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;

namespace SalesManagement.Api.Purchasing;

public sealed partial class PurchasingService
{
    private const short PayableDirection = 2;
    private const short PurchaseMovement = 2;
    private const short CashExpenseCounterType = 6;

    public async Task<PurchaseDocumentResponse> PostAsync(long id, PostPurchaseRequest input, long actorId, Guid key, CancellationToken ct)
    {
        if (input.ExpectedVersion is not { Length: 8 })
            throw Invalid("expectedVersion", "invalid_row_version");

        var storeId = await RequireStoreAsync(ct);
        return await posting.ExecuteAsync(storeId, actorId, PostOperation, key, new { id, input }, async transactionCt =>
        {
            var document = await FindAsync(storeId, id, transactionCt);
            CheckDraftVersion(document, input.ExpectedVersion);
            var now = clock.GetUtcNow();
            var vietnamToday = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
            if (document.BusinessDate > vietnamToday)
                throw Invalid("businessDate", "purchase_future_business_date");

            var lines = await ReadLinesAsync(storeId, id, transactionCt);
            var payment = await PurchasePayments(storeId).SingleOrDefaultAsync(x => x.SourceDocumentId == id, transactionCt);
            if (!MatchesDraftPayment(document, payment))
                throw Conflict("cashAccountId", "purchase_payment_draft_mismatch");

            var revalidated = await RevalidateDraftAsync(document, lines, payment, transactionCt);
            db.Documents.Attach(document);
            db.Entry(document).Property(x => x.RowVersion).OriginalValue = input.ExpectedVersion;
            var utc = now.UtcDateTime;
            var stockTransfers = await ApplyStockAsync(document, lines, utc, actorId, transactionCt);
            var debt = CreatePayable(document);
            var cashTransfer = await ApplyPaymentAsync(document, payment, utc, actorId, transactionCt);
            await UpdateLatestPurchasePricesAsync(document, lines, actorId, utc, transactionCt);

            document.Number = await ReserveNumberAsync(storeId, PurchaseType, "MH", document.BusinessDate.Year, transactionCt);
            document.Status = Posted;
            document.PostedBy = actorId;
            document.PostedAtUtc = utc;
            document.UpdatedAtUtc = utc;
            document.UpdatedByUserId = actorId;
            document.PartnerNameSnapshot = revalidated.Supplier.FullName;
            document.PartnerAddressSnapshot = revalidated.Supplier.Address;

            foreach (var pair in lines.Zip(revalidated.Lines))
            {
                db.DocumentLines.Attach(pair.First);
                pair.First.ProductNameSnapshot = pair.Second.ProductNameSnapshot;
                pair.First.ProductCodeSnapshot = pair.Second.ProductCodeSnapshot;
                pair.First.UnitNameSnapshot = pair.Second.UnitNameSnapshot;
            }

            await db.SaveChangesAsync(transactionCt);
            db.StockMovements.AddRange(stockTransfers);
            if (cashTransfer is not null)
                db.CashMovements.Add(cashTransfer);
            if (debt is not null)
            {
                db.DebtMovements.Add(new DebtMovement
                {
                    StoreId = storeId, DebtItemId = debt.Id, BusinessDate = document.BusinessDate, PostedAtUtc = utc,
                    AmountDelta = debt.OriginalAmount, SourceDocumentId = id, MovementType = PurchaseMovement, UserId = actorId
                });
            }

            var correlation = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId)
                ? traceId : Guid.NewGuid();
            db.AuditLogs.Add(AdministrationAudit.Create(storeId, actorId, "PurchasePosted", "Document", id, correlation, utc));
            await db.SaveChangesAsync(transactionCt);
            return ToResponse(document, lines, payment);
        }, ct, result => result.Id.ToString(CultureInfo.InvariantCulture));
    }

    private async Task<PreparedDraft> RevalidateDraftAsync(Document document, IReadOnlyList<DocumentLine> lines,
        Payment? payment, CancellationToken ct)
    {
        var inputs = lines.Select(line => new PurchaseLineRequest(line.ProductId, line.WarehouseId, line.UnitId,
            line.QuantityEntered, line.UnitPrice, line.IsPromotion)).ToArray();
        PreparedDraft draft;
        try
        {
            draft = await PrepareDraftAsync(document.StoreId, new PurchaseDraftRequest(document.PartnerId.GetValueOrDefault(),
                document.BusinessDate, document.DueDate, document.Note, document.DiscountAmount, null, document.PaidAtPosting,
                payment?.CashAccountId, inputs), ct);
        }
        catch (OperationFailure error) when (error.Status == 422)
        {
            throw new OperationFailure(409, "purchase_draft_stale", error.Field);
        }
        if (draft.Subtotal != document.Subtotal || draft.Total != document.Total ||
            !lines.Select(Amounts).SequenceEqual(draft.Lines.Select(Amounts)))
            throw Conflict("lines", "purchase_draft_stale");
        return draft;
    }

    private static (decimal Factor, decimal Quantity, decimal Gross, decimal Discount, decimal Net) Amounts(DocumentLine line) =>
        (line.FactorSnapshot, line.QuantityBase, line.GrossAmount, line.AllocatedDiscount, line.NetAmount);

    private static bool MatchesDraftPayment(Document document, Payment? payment) =>
        document.PaidAtPosting == 0 ? payment is null :
        payment is { Status: 0, Direction: CashOut } && payment.Amount == document.PaidAtPosting &&
        payment.PartnerId == document.PartnerId && payment.BusinessDate == document.BusinessDate;

    private async Task<IReadOnlyList<StockMovement>> ApplyStockAsync(Document document, IReadOnlyList<DocumentLine> lines,
        DateTime now, long actorId, CancellationToken ct)
    {
        var productIds = lines.Select(x => x.ProductId).Distinct().ToArray();
        var warehouseIds = lines.Select(x => x.WarehouseId).Distinct().ToArray();
        var stocks = await db.StockBalances.Where(x => x.StoreId == document.StoreId && productIds.Contains(x.ProductId) &&
            warehouseIds.Contains(x.WarehouseId)).OrderBy(x => x.WarehouseId).ThenBy(x => x.ProductId)
            .ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), ct);
        var movements = new List<StockMovement>(lines.Count);
        foreach (var group in lines.GroupBy(x => (x.WarehouseId, x.ProductId))
            .OrderBy(x => x.Key.WarehouseId).ThenBy(x => x.Key.ProductId))
        {
            if (!stocks.TryGetValue(group.Key, out var stock))
            {
                stock = new StockBalance { StoreId = document.StoreId, WarehouseId = group.Key.WarehouseId, ProductId = group.Key.ProductId };
                db.StockBalances.Add(stock);
            }
            else if (stock.LastBusinessDate > document.BusinessDate)
            {
                throw Conflict("businessDate", "purchase_stock_business_date_conflict");
            }

            var nextQuantity = stock.QuantityBase + group.Sum(x => x.QuantityBase);
            var nextValue = stock.ValueVnd + group.Sum(x => x.NetAmount);
            if (!QuantityConversion.FitsCatalogDecimal(nextQuantity) || !IsVnd(nextValue))
                throw Conflict("lines", "purchase_stock_balance_out_of_range");
            stock.QuantityBase = nextQuantity;
            stock.ValueVnd = nextValue;
            stock.LastBusinessDate = document.BusinessDate;

            movements.AddRange(group.Select(line => new StockMovement
            {
                StoreId = document.StoreId, WarehouseId = line.WarehouseId, ProductId = line.ProductId,
                DocumentLineId = line.Id, BusinessDate = document.BusinessDate, PostedAtUtc = now, UserId = actorId,
                MovementType = PurchaseMovement, QuantityDelta = line.QuantityBase, ValueDelta = line.NetAmount,
                CostUnitSnapshot = UnitCost(line.NetAmount, line.QuantityBase)
            }));
        }

        return movements;
    }

    private DebtItem? CreatePayable(Document document)
    {
        var unpaid = document.Total - document.PaidAtPosting;
        if (unpaid == 0)
            return null;

        var item = new DebtItem
        {
            StoreId = document.StoreId, PartnerId = document.PartnerId!.Value, Direction = PayableDirection,
            SourceDocumentId = document.Id, IssueDate = document.BusinessDate, DueDate = document.DueDate,
            OriginalAmount = unpaid, OutstandingAmount = unpaid, LastBusinessDate = document.BusinessDate
        };
        db.DebtItems.Add(item);
        return item;
    }

    private async Task<CashMovement?> ApplyPaymentAsync(Document document, Payment? payment, DateTime now, long actorId,
        CancellationToken ct)
    {
        if (payment is null)
            return null;

        var balance = await db.CashBalances.SingleOrDefaultAsync(x => x.CashAccountId == payment.CashAccountId, ct);
        if (balance?.LastBusinessDate > document.BusinessDate)
            throw Conflict("businessDate", "purchase_cash_business_date_conflict");
        if (balance is null || balance.BalanceVnd < payment.Amount)
            throw Conflict("paidAmount", "purchase_cash_insufficient");

        balance.BalanceVnd -= payment.Amount;
        balance.LastBusinessDate = document.BusinessDate;
        payment.Number = await ReserveNumberAsync(document.StoreId, CashExpenseCounterType, "PC", document.BusinessDate.Year, ct);
        payment.Status = Posted;
        payment.PostedAtUtc = now;
        payment.PostedByUserId = actorId;
        payment.UpdatedAtUtc = now;
        payment.UpdatedByUserId = actorId;
        return new CashMovement
        {
            StoreId = document.StoreId, CashAccountId = payment.CashAccountId, PaymentId = payment.Id,
            BusinessDate = document.BusinessDate, PostedAtUtc = now, UserId = actorId, AmountDelta = -payment.Amount
        };
    }

    private async Task UpdateLatestPurchasePricesAsync(Document document, IReadOnlyList<DocumentLine> lines,
        long actorId, DateTime now, CancellationToken ct)
    {
        var productIds = lines.Select(x => x.ProductId).Distinct().ToArray();
        var productsWithNewerPurchase = (await (
            from pastLine in db.DocumentLines.AsNoTracking()
            join purchase in Documents(document.StoreId).AsNoTracking() on pastLine.DocumentId equals purchase.Id
            where purchase.Status == Posted && purchase.BusinessDate > document.BusinessDate && productIds.Contains(pastLine.ProductId)
            select pastLine.ProductId).Distinct().ToListAsync(ct)).ToHashSet();
        var products = await db.Products.Where(x => x.StoreId == document.StoreId && productIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        foreach (var group in lines.GroupBy(x => x.ProductId).OrderBy(x => x.Key))
        {
            if (productsWithNewerPurchase.Contains(group.Key))
                continue;
            var product = products[group.Key];
            product.LastPurchasePrice = UnitCost(group.Sum(x => x.NetAmount), group.Sum(x => x.QuantityBase));
            product.UpdatedAtUtc = now;
            product.UpdatedByUserId = actorId;
        }
    }

    private async Task<string> ReserveNumberAsync(long storeId, short docType, string prefix, int year, CancellationToken ct)
    {
        var counter = await db.DocumentCounters.SingleOrDefaultAsync(x => x.StoreId == storeId &&
            x.DocType == docType && x.BusinessYear == year, ct);
        if (counter is null)
        {
            counter = new DocumentCounter { StoreId = storeId, DocType = docType, BusinessYear = (short)year };
            db.DocumentCounters.Add(counter);
        }

        var next = counter.NextNumber;
        if (next == long.MaxValue)
            throw Conflict("businessDate", "purchase_number_exhausted");
        counter.NextNumber++;
        return FormattableString.Invariant($"{prefix}-{year:D4}-{next:D6}");
    }

    private static decimal UnitCost(decimal value, decimal quantity)
    {
        var scaled = RoundPositiveRatio((BigInteger)value * (BigInteger)(QuantityScale * QuantityScale),
            ToScaledQuantity(quantity));
        return scaled <= (BigInteger)MaxVnd ? (decimal)scaled / QuantityScale :
            throw Invalid("lines", "purchase_unit_cost_out_of_range");
    }
}
