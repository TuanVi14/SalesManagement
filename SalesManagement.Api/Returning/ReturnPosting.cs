using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Returning;

internal sealed class ReturnPosting(AppDbContext db, PostingTransaction posting, TimeProvider clock)
{
    internal const short SaleReturn = 3;
    internal const short PurchaseReturn = 4;
    internal const short Posted = 1;

    internal Task<PostedReturn> PostAsync(long storeId, short returnType, long id, byte[]? expectedVersion,
        long? cashAccountId, decimal? confirmedRefundAmount, bool canRefund, long actorId, Guid key, CancellationToken ct)
    {
        if (expectedVersion is not { Length: 8 })
            throw new OperationFailure(422, "invalid_row_version", "expectedVersion");
        if (confirmedRefundAmount is { } amount &&
            (amount is < 0 or > ReturnAmounts.MaxVnd || decimal.Truncate(amount) != amount))
            throw new OperationFailure(422, "invalid_return_refund_amount", "confirmedRefundAmount");

        return posting.ExecuteAsync(storeId, actorId, "return.post", key,
            new { returnType, id, expectedVersion, cashAccountId, confirmedRefundAmount }, async transactionCt =>
            {
                var document = await db.Documents.SingleOrDefaultAsync(x => x.StoreId == storeId &&
                    x.DocType == returnType && x.Id == id, transactionCt)
                    ?? throw new OperationFailure(404, "return_not_found");
                if (document.Status != 0)
                    throw new OperationFailure(409, "return_not_draft", "status");
                if (!expectedVersion.AsSpan().SequenceEqual(document.RowVersion))
                    throw new OperationFailure(409, "stale_row_version", "expectedVersion");
                var sale = returnType == SaleReturn;
                var source = await FindOriginalAsync(db, storeId, document.OriginalDocumentId, returnType, transactionCt);
                var now = clock.GetUtcNow();
                var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
                if (document.BusinessDate < source.BusinessDate || document.BusinessDate > today)
                    throw new OperationFailure(422, "return_invalid_business_date", "businessDate");

                var lines = await db.DocumentLines.Where(x => x.StoreId == storeId && x.DocumentId == document.Id)
                    .OrderBy(x => x.LineNo).ToArrayAsync(transactionCt);
                var draftAmounts = lines.Select(line => (line.NetAmount, line.AllocatedDiscount)).ToArray();
                await ApplyHistoricalAsync(db, source, lines, transactionCt);
                if (!draftAmounts.SequenceEqual(lines.Select(line => (line.NetAmount, line.AllocatedDiscount))))
                    throw new OperationFailure(409, "return_draft_amount_changed", "lines");
                document.Subtotal = lines.Sum(x => x.GrossAmount);
                document.DiscountAmount = lines.Sum(x => x.AllocatedDiscount);
                document.Total = lines.Sum(x => x.NetAmount);
                if (document.Subtotal > ReturnAmounts.MaxVnd)
                    throw new OperationFailure(422, "return_lines_out_of_range", "lines");

                var utc = now.UtcDateTime;
                document.Number = await ReturnLedger.ReserveNumberAsync(db, document, returnType, sale ? "TBH" : "TMH", transactionCt);
                document.Status = Posted;
                document.PostedAtUtc = utc;
                document.PostedBy = actorId;
                document.UpdatedAtUtc = utc;
                document.UpdatedByUserId = actorId;
                await ReturnLedger.ApplyStockAsync(db, document, lines, sale, actorId, utc, transactionCt);
                var settlement = await ReturnLedger.ApplySettlementAsync(db, document, source, sale, cashAccountId,
                    confirmedRefundAmount, canRefund, actorId, utc, transactionCt);
                var correlation = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId)
                    ? traceId : Guid.NewGuid();
                db.AuditLogs.Add(AdministrationAudit.Create(storeId, actorId, sale ? "SaleReturnPosted" : "PurchaseReturnPosted",
                    "Document", document.Id, correlation, utc));
                await db.SaveChangesAsync(transactionCt);
                return new PostedReturn(document, lines, settlement.Payment, settlement.DebtReduction);
            }, ct, result => result.Document.Id.ToString(CultureInfo.InvariantCulture));
    }

    internal static async Task<Document> FindOriginalAsync(AppDbContext db, long storeId, long? id, short returnType,
        CancellationToken ct)
    {
        var type = returnType == SaleReturn ? (short)1 : (short)2;
        var original = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x =>
            x.StoreId == storeId && x.Id == id && x.DocType == type, ct)
            ?? throw new OperationFailure(404, "return_original_not_found", "originalDocumentId");
        if (original.Status != Posted)
            throw new OperationFailure(409, "return_original_not_posted", "originalDocumentId");
        return original;
    }

    internal static async Task ApplyHistoricalAsync(AppDbContext db, Document source, IReadOnlyList<DocumentLine> lines,
        CancellationToken ct)
    {
        if (lines.Count == 0 || lines.Select(x => x.OriginalLineId).Distinct().Count() != lines.Count)
            throw new OperationFailure(422, "return_invalid_lines", "lines");
        var originalLines = await db.DocumentLines.AsNoTracking().Where(x => x.StoreId == source.StoreId &&
            x.DocumentId == source.Id).ToDictionaryAsync(x => x.Id, ct);
        var history = await ReadHistoryAsync(db, source, ct);
        foreach (var line in lines)
        {
            if (line.OriginalLineId is not { } originalId || !originalLines.TryGetValue(originalId, out var original))
                throw new OperationFailure(422, "return_invalid_original_line", "lines");
            var previous = history.GetValueOrDefault(originalId) ?? new ReturnedLine(0, 0, 0, 0);
            if (line.QuantityBase <= 0 || line.QuantityBase > original.QuantityBase - previous.Quantity)
                throw new OperationFailure(409, "return_quantity_exceeds_remaining", "lines");

            line.NetAmount = ReturnAmounts.Historical(original.NetAmount, original.QuantityBase, previous.Net,
                previous.Quantity, line.QuantityBase);
            line.AllocatedDiscount = ReturnAmounts.Historical(original.AllocatedDiscount, original.QuantityBase,
                previous.Discount, previous.Quantity, line.QuantityBase);
            line.GrossAmount = line.NetAmount + line.AllocatedDiscount;
            if (source.DocType == 1)
            {
                if (original.CostAmount is not { } originalCost)
                    throw new OperationFailure(409, "return_original_cost_missing", "lines");
                line.CostAmount = ReturnAmounts.Historical(originalCost, original.QuantityBase, previous.Cost,
                    previous.Quantity, line.QuantityBase);
            }
        }
    }

    internal static Task<Dictionary<long, ReturnedLine>> ReadHistoryAsync(AppDbContext db, Document source, CancellationToken ct)
    {
        var returnType = source.DocType == 1 ? SaleReturn : PurchaseReturn;
        return (from line in db.DocumentLines.AsNoTracking()
                join document in db.Documents.AsNoTracking() on line.DocumentId equals document.Id
                where document.StoreId == source.StoreId && line.StoreId == source.StoreId &&
                    document.OriginalDocumentId == source.Id && document.DocType == returnType &&
                    document.Status == Posted && line.OriginalLineId != null
                group line by line.OriginalLineId!.Value into historical
                select new
                {
                    OriginalLineId = historical.Key, Quantity = historical.Sum(x => x.QuantityBase),
                    Net = historical.Sum(x => x.NetAmount), Discount = historical.Sum(x => x.AllocatedDiscount),
                    Cost = historical.Sum(x => x.CostAmount ?? 0)
                }).ToDictionaryAsync(x => x.OriginalLineId, x => new ReturnedLine(x.Quantity, x.Net, x.Discount, x.Cost), ct);
    }

    internal sealed record ReturnedLine(decimal Quantity, decimal Net, decimal Discount, decimal Cost);
    internal sealed record PostedReturn(Document Document, DocumentLine[] Lines, Payment? Payment, decimal DebtReduction);
}
