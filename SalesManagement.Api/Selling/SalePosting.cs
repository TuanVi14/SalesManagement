using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Selling;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;

namespace SalesManagement.Api.Selling;

public sealed partial class SalesService
{
    private const short ReceivableDirection = 1;
    private const short SaleStockMovement = 3;
    private const short DebtInvoiceMovement = 2;
    private const short CashReceiptCounterType = 5;

    public async Task<SaleDocumentResponse> PostAsync(long id, PostSaleRequest input, long actorId, Guid key, CancellationToken ct, bool includeCost = false)
    {
        if (input.ExpectedVersion is not { Length: 8 })
            throw Invalid("expectedVersion", "invalid_row_version");

        var storeId = await RequireStoreAsync(ct);
        var result = await posting.ExecuteAsync(storeId, actorId, PostOperation, key, new { id, input }, async transactionCt =>
        {
            var document = await FindAsync(storeId, id, transactionCt);
            CheckDraftVersion(document, input.ExpectedVersion);
            var now = clock.GetUtcNow();
            var vietnamToday = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
            if (document.BusinessDate > vietnamToday)
                throw Invalid("businessDate", "sale_future_business_date");

            var lines = await ReadLinesAsync(storeId, id, transactionCt);
            var payment = await SaleReceipts(storeId).SingleOrDefaultAsync(x => x.SourceDocumentId == id, transactionCt);
            if (!MatchesDraftPayment(document, payment))
                throw Conflict("cashAccountId", "sale_payment_draft_mismatch");

            var revalidated = await RevalidateDraftAsync(document, lines, payment, transactionCt);
            db.Documents.Attach(document);
            db.Entry(document).Property(x => x.RowVersion).OriginalValue = input.ExpectedVersion;
            var utc = now.UtcDateTime;
            var stockTransfers = await ApplyStockAsync(document, lines, utc, actorId, transactionCt);
            var debt = await CreateReceivableAsync(document, transactionCt);
            var cashTransfer = await ApplyPaymentAsync(document, payment, utc, actorId, transactionCt);

            document.Number = await ReserveNumberAsync(storeId, SaleType, "BH", document.BusinessDate.Year, transactionCt);
            document.Status = Posted;
            document.PostedBy = actorId;
            document.PostedAtUtc = utc;
            document.UpdatedAtUtc = utc;
            document.UpdatedByUserId = actorId;
            document.PartnerNameSnapshot = revalidated.Customer?.FullName ?? "Khách lẻ";
            document.PartnerAddressSnapshot = revalidated.Customer?.Address;

            foreach (var pair in lines.Zip(revalidated.Lines))
            {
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
                    AmountDelta = debt.OriginalAmount, SourceDocumentId = id, MovementType = DebtInvoiceMovement, UserId = actorId
                });
            }

            var correlation = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId)
                ? traceId : Guid.NewGuid();
            db.AuditLogs.Add(AdministrationAudit.Create(storeId, actorId, "SalePosted", "Document", id, correlation, utc));
            await db.SaveChangesAsync(transactionCt);
            return ToResponse(document, lines, payment, includeCost: true);
        }, ct, response => response.Id.ToString(CultureInfo.InvariantCulture));
        return includeCost ? result : RedactCost(result);
    }

    private async Task<PreparedDraft> RevalidateDraftAsync(Document document, IReadOnlyList<DocumentLine> lines,
        Payment? payment, CancellationToken ct)
    {
        var inputs = lines.Select(line => new SaleLineRequest(line.ProductId, line.WarehouseId, line.UnitId,
            line.QuantityEntered, line.UnitPrice, line.IsPromotion)).ToArray();
        PreparedDraft draft;
        try
        {
            draft = await PrepareDraftAsync(document.StoreId, new SaleDraftRequest(document.PartnerId,
                document.BusinessDate, document.DueDate, document.Note, document.DiscountAmount, null, document.PaidAtPosting,
                payment?.CashAccountId, inputs), ct);
        }
        catch (OperationFailure error) when (error.Status == 422)
        {
            throw new OperationFailure(409, "sale_draft_stale", error.Field);
        }
        if (draft.Subtotal != document.Subtotal || draft.Total != document.Total ||
            !lines.Select(Amounts).SequenceEqual(draft.Lines.Select(Amounts)))
            throw Conflict("lines", "sale_draft_stale");
        return draft;
    }

    private static (decimal Factor, decimal Quantity, decimal Gross, decimal Discount, decimal Net) Amounts(DocumentLine line) =>
        (line.FactorSnapshot, line.QuantityBase, line.GrossAmount, line.AllocatedDiscount, line.NetAmount);

    private static bool MatchesDraftPayment(Document document, Payment? payment) =>
        document.PaidAtPosting == 0 ? payment is null :
        payment is { Status: 0, Direction: CashIn } && payment.Amount == document.PaidAtPosting &&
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
            var quantity = group.Sum(x => x.QuantityBase);
            if (!stocks.TryGetValue(group.Key, out var stock) || stock.QuantityBase < quantity)
                throw Conflict("lines", "sale_stock_insufficient");
            if (stock.LastBusinessDate > document.BusinessDate)
                throw Conflict("businessDate", "sale_stock_business_date_conflict");

            var scaledQuantity = ToScaledQuantity(quantity);
            var totalCost = quantity == stock.QuantityBase ? (BigInteger)stock.ValueVnd :
                RoundPositiveRatio((BigInteger)stock.ValueVnd * scaledQuantity, ToScaledQuantity(stock.QuantityBase));
            stock.QuantityBase -= quantity;
            stock.ValueVnd -= (decimal)totalCost;
            stock.LastBusinessDate = document.BusinessDate;

            var allocations = group.Select(line =>
            {
                var amount = BigInteger.DivRem(totalCost * ToScaledQuantity(line.QuantityBase), scaledQuantity, out var remainder);
                return (Line: line, Amount: (decimal)amount, Remainder: remainder);
            }).OrderByDescending(x => x.Remainder).ThenBy(x => x.Line.LineNo).ToArray();
            var extras = (int)((decimal)totalCost - allocations.Sum(x => x.Amount));
            for (var i = 0; i < allocations.Length; i++)
            {
                var (line, initialAmount, _) = allocations[i];
                var amount = initialAmount + (i < extras ? 1m : 0m);
                db.DocumentLines.Attach(line);
                line.CostAmount = amount;
                line.CostUnitSnapshot = UnitCost(amount, line.QuantityBase);
                movements.Add(new StockMovement
                {
                    StoreId = document.StoreId, WarehouseId = line.WarehouseId, ProductId = line.ProductId,
                    DocumentLineId = line.Id, BusinessDate = document.BusinessDate, PostedAtUtc = now, UserId = actorId,
                    MovementType = SaleStockMovement, QuantityDelta = -line.QuantityBase, ValueDelta = -amount,
                    CostUnitSnapshot = line.CostUnitSnapshot
                });
            }
        }

        return movements;
    }

    private async Task<DebtItem?> CreateReceivableAsync(Document document, CancellationToken ct)
    {
        var unpaid = document.Total - document.PaidAtPosting;
        if (unpaid == 0)
            return null;

        if (await db.DebtItems.AnyAsync(x => x.StoreId == document.StoreId && x.PartnerId == document.PartnerId &&
            x.Direction == ReceivableDirection && x.LastBusinessDate > document.BusinessDate, ct))
            throw Conflict("businessDate", "sale_debt_business_date_conflict");

        var item = new DebtItem
        {
            StoreId = document.StoreId, PartnerId = document.PartnerId!.Value, Direction = ReceivableDirection,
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
            throw Conflict("businessDate", "sale_cash_business_date_conflict");
        if (balance is null)
        {
            balance = new CashBalance { CashAccountId = payment.CashAccountId };
            db.CashBalances.Add(balance);
        }
        if (!IsVnd(balance.BalanceVnd + payment.Amount))
            throw Conflict("paidAmount", "sale_cash_balance_out_of_range");
        balance.BalanceVnd += payment.Amount;
        balance.LastBusinessDate = document.BusinessDate;
        payment.Number = await ReserveNumberAsync(document.StoreId, CashReceiptCounterType, "PT", document.BusinessDate.Year, ct);
        payment.Status = Posted;
        payment.PostedAtUtc = now;
        payment.PostedByUserId = actorId;
        payment.UpdatedAtUtc = now;
        payment.UpdatedByUserId = actorId;
        return new CashMovement
        {
            StoreId = document.StoreId, CashAccountId = payment.CashAccountId, PaymentId = payment.Id,
            BusinessDate = document.BusinessDate, PostedAtUtc = now, UserId = actorId, AmountDelta = payment.Amount
        };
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
            throw Conflict("businessDate", "sale_number_exhausted");
        counter.NextNumber++;
        return FormattableString.Invariant($"{prefix}-{year:D4}-{next:D6}");
    }

    private static decimal UnitCost(decimal value, decimal quantity)
    {
        var scaled = RoundPositiveRatio((BigInteger)value * (BigInteger)(QuantityScale * QuantityScale),
            ToScaledQuantity(quantity));
        return scaled <= (BigInteger)MaxVnd ? (decimal)scaled / QuantityScale :
            throw Invalid("lines", "sale_unit_cost_out_of_range");
    }
}
