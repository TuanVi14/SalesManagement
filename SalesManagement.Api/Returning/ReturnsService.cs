using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Returning;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Returning;

public sealed class ReturnsService(AppDbContext db, PostingTransaction transaction, TimeProvider clock)
{
    internal async Task<PagedResult<ReturnOriginSummary>> ListOriginsAsync(short type, string? search, int page,
        int pageSize, CancellationToken ct)
    {
        var storeId = await StoreIdAsync(ct);
        var originalType = type == ReturnPosting.SaleReturn ? 1 : 2;
        var query = db.Documents.AsNoTracking().Where(x => x.StoreId == storeId && x.DocType == originalType && x.Status == 1);
        query = Search(query, search);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.BusinessDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ReturnOriginSummary(x.Id, x.Number, x.BusinessDate, x.PartnerNameSnapshot, x.Total))
            .ToArrayAsync(ct);
        return new PagedResult<ReturnOriginSummary>(rows, page, pageSize, total);
    }

    internal async Task<ReturnOriginResponse> GetOriginAsync(short type, long id, CancellationToken ct)
    {
        var storeId = await StoreIdAsync(ct);
        var source = await ReturnPosting.FindOriginalAsync(db, storeId, id, type, ct);
        var lines = await LoadLines(storeId, id).AsNoTracking().ToArrayAsync(ct);
        var history = await ReturnPosting.ReadHistoryAsync(db, source, ct);
        var outstanding = await OutstandingAsync(storeId, id, type, ct);
        return new ReturnOriginResponse(new(source.Id, source.Number, source.BusinessDate, source.PartnerNameSnapshot, source.Total),
            outstanding, lines.Select(line => new ReturnOriginLine(line.Id, line.LineNo, line.ProductId, line.ProductCodeSnapshot,
                line.ProductNameSnapshot, line.UnitId, line.UnitNameSnapshot, line.WarehouseId, line.QuantityEntered,
                line.FactorSnapshot, line.QuantityBase, line.QuantityBase - (history.GetValueOrDefault(line.Id)?.Quantity ?? 0),
                line.NetAmount, line.IsPromotion)).ToArray());
    }

    internal async Task<PagedResult<ReturnSummary>> ListAsync(short type, string? search, short? status,
        DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct)
    {
        if (fromDate > toDate)
            throw new OperationFailure(422, "return_invalid_date_range", "toDate");
        var storeId = await StoreIdAsync(ct);
        var query = Search(Returns(storeId, type).AsNoTracking(), search);
        if (status is { } selectedStatus)
            query = query.Where(x => x.Status == selectedStatus);
        if (fromDate is { } from)
            query = query.Where(x => x.BusinessDate >= from);
        if (toDate is { } to)
            query = query.Where(x => x.BusinessDate <= to);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.BusinessDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ReturnSummary(x.Id, x.Number, x.Status, x.BusinessDate, x.OriginalDocumentId!.Value,
                x.PartnerNameSnapshot, x.Total)).ToArrayAsync(ct);
        return new PagedResult<ReturnSummary>(rows, page, pageSize, total);
    }

    internal async Task<ReturnDocumentResponse> GetAsync(short type, long id, bool includeCost, CancellationToken ct)
    {
        var storeId = await StoreIdAsync(ct);
        var document = await FindAsync(Returns(storeId, type).AsNoTracking(), id, ct);
        var lines = await LoadLines(storeId, id).AsNoTracking().ToArrayAsync(ct);
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.StoreId == storeId &&
            x.SourceDocumentId == id && (x.Purpose == 7 || x.Purpose == 8), ct);
        var debt = document.Status != 0 ? document.Total - document.PaidAtPosting :
            Math.Min(document.Total, await OutstandingAsync(storeId, document.OriginalDocumentId!.Value, type, ct));
        return ToResponse(document, lines, payment, debt, includeCost);
    }

    internal async Task<ReturnPreviewResponse> PreviewAsync(short type, ReturnDraftRequest input, bool includeCost, CancellationToken ct)
    {
        ValidateDraft(input);
        var storeId = await StoreIdAsync(ct);
        var draft = await PrepareDraftAsync(type, storeId, input, clock.GetUtcNow(), ct);
        var outstanding = await OutstandingAsync(storeId, draft.Source.Id, type, ct);
        var reduction = Math.Min(draft.Total, outstanding);
        return new ReturnPreviewResponse(draft.Total, draft.Subtotal, draft.DiscountAmount, outstanding, reduction,
            draft.Total - reduction, MapLines(draft.Lines, includeCost));
    }

    internal async Task<ReturnDocumentResponse> SaveDraftAsync(short type, long? id, ReturnDraftRequest input, long actor,
        bool includeCost, CancellationToken ct)
    {
        ValidateDraft(input);
        if (id is not null && input.ExpectedVersion is not { Length: 8 })
            throw new OperationFailure(422, "invalid_row_version", "expectedVersion");
        var storeId = await StoreIdAsync(ct);
        return await transaction.ExecuteWriteAsync(async () =>
        {
            var now = clock.GetUtcNow();
            var document = id is { } existingId ? await FindAsync(Returns(storeId, type), existingId, ct) :
                new Document { StoreId = storeId, DocType = type, CreatedBy = actor, CreatedAtUtc = now.UtcDateTime };
            if (id is not null)
            {
                if (document.Status != 0)
                    throw new OperationFailure(409, "return_not_draft", "status");
                if (!input.ExpectedVersion!.AsSpan().SequenceEqual(document.RowVersion))
                    throw new OperationFailure(409, "stale_row_version", "expectedVersion");
            }

            var draft = await PrepareDraftAsync(type, storeId, input, now, ct);
            var source = draft.Source;
            var lines = draft.Lines;

            document.BusinessDate = input.BusinessDate;
            document.OriginalDocumentId = source.Id;
            document.PartnerId = source.PartnerId;
            document.PartnerNameSnapshot = source.PartnerNameSnapshot;
            document.PartnerAddressSnapshot = source.PartnerAddressSnapshot;
            document.Note = input.Note?.Trim();
            document.Subtotal = draft.Subtotal;
            document.DiscountAmount = draft.DiscountAmount;
            document.Total = draft.Total;
            document.UpdatedAtUtc = now.UtcDateTime;
            document.UpdatedByUserId = actor;
            if (id is null)
                db.Documents.Add(document);
            else
            {
                db.Entry(document).Property(x => x.UpdatedAtUtc).IsModified = true;
                db.DocumentLines.RemoveRange(await LoadLines(storeId, document.Id).ToArrayAsync(ct));
            }
            await db.SaveChangesAsync(ct);

            foreach (var line in lines)
                line.DocumentId = document.Id;
            db.DocumentLines.AddRange(lines);
            await db.SaveChangesAsync(ct);
            var debt = Math.Min(document.Total, await OutstandingAsync(storeId, source.Id, type, ct));
            return ToResponse(document, lines, null, debt, includeCost);
        }, ct);
    }

    private static void ValidateDraft(ReturnDraftRequest input)
    {
        if (input.Lines is not { Count: > 0 and <= 200 } || input.Note?.Length > 1000)
            throw new OperationFailure(422, "return_invalid_draft");
    }

    private async Task<PreparedDraft> PrepareDraftAsync(short type, long storeId, ReturnDraftRequest input,
        DateTimeOffset now, CancellationToken ct)
    {
        var source = await ReturnPosting.FindOriginalAsync(db, storeId, input.OriginalDocumentId, type, ct);
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
        if (input.BusinessDate < source.BusinessDate || input.BusinessDate > today)
            throw new OperationFailure(422, "return_invalid_business_date", "businessDate");
        var originalLines = await LoadLines(storeId, source.Id).AsNoTracking().ToDictionaryAsync(x => x.Id, ct);
        var lines = input.Lines.Select((line, index) => DraftLine(storeId, originalLines, line, index + 1)).ToArray();
        await ReturnPosting.ApplyHistoricalAsync(db, source, lines, ct);
        var subtotal = lines.Sum(x => x.GrossAmount);
        if (subtotal > ReturnAmounts.MaxVnd)
            throw new OperationFailure(422, "return_lines_out_of_range", "lines");
        return new PreparedDraft(source, lines, subtotal, lines.Sum(x => x.AllocatedDiscount), lines.Sum(x => x.NetAmount));
    }

    private sealed record PreparedDraft(Document Source, DocumentLine[] Lines, decimal Subtotal, decimal DiscountAmount, decimal Total);

    internal async Task<ReturnDocumentResponse> PostAsync(short type, long id, PostReturnRequest input, long actor,
        Guid key, bool includeCost, bool canRefund, CancellationToken ct)
    {
        var storeId = await StoreIdAsync(ct);
        var posted = await new ReturnPosting(db, transaction, clock).PostAsync(storeId, type, id, input.ExpectedVersion,
            input.CashAccountId, input.ConfirmedRefundAmount, canRefund, actor, key, ct);
        return ToResponse(posted.Document, posted.Lines, posted.Payment, posted.DebtReduction, includeCost);
    }

    private static DocumentLine DraftLine(long storeId, IReadOnlyDictionary<long, DocumentLine> originalLines,
        ReturnLineRequest? input, int lineNo)
    {
        if (input is null || !originalLines.TryGetValue(input.OriginalLineId, out var source))
            throw new OperationFailure(422, "return_invalid_original_line", "lines");
        decimal quantity;
        try
        {
            quantity = QuantityConversion.ToBaseQuantity(input.Quantity, source.FactorSnapshot);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new OperationFailure(422, "return_invalid_quantity", "lines");
        }
        return new DocumentLine
        {
            StoreId = storeId, LineNo = lineNo, OriginalLineId = source.Id, WarehouseId = source.WarehouseId,
            ProductId = source.ProductId, UnitId = source.UnitId, ProductCodeSnapshot = source.ProductCodeSnapshot,
            ProductNameSnapshot = source.ProductNameSnapshot, UnitNameSnapshot = source.UnitNameSnapshot,
            QuantityEntered = input.Quantity, QuantityBase = quantity, FactorSnapshot = source.FactorSnapshot,
            UnitPrice = source.UnitPrice, IsPromotion = source.IsPromotion
        };
    }

    private static ReturnDocumentResponse ToResponse(Document document, IReadOnlyList<DocumentLine> lines, Payment? payment,
        decimal debt, bool includeCost) =>
        new(document.Id, document.Number, document.Status, document.BusinessDate, document.OriginalDocumentId!.Value,
            document.PartnerId, document.PartnerNameSnapshot, document.Note, document.Subtotal, document.DiscountAmount, document.Total,
            debt, document.Total - debt, payment?.CashAccountId, payment?.Number, document.RowVersion, MapLines(lines, includeCost),
            includeCost && document.DocType == ReturnPosting.PurchaseReturn && document.Status != 0
                ? document.Total - lines.Sum(x => x.CostAmount!.Value) : null);

    private static ReturnLineResponse[] MapLines(IReadOnlyList<DocumentLine> lines, bool includeCost) =>
        lines.Select(line => new ReturnLineResponse(line.Id, line.LineNo, line.OriginalLineId!.Value, line.ProductId,
                line.ProductCodeSnapshot, line.ProductNameSnapshot, line.UnitId, line.UnitNameSnapshot, line.WarehouseId,
                line.QuantityEntered, line.FactorSnapshot, line.QuantityBase, line.UnitPrice, line.IsPromotion, line.GrossAmount,
                line.AllocatedDiscount, line.NetAmount, includeCost ? line.CostAmount : null,
                includeCost ? line.CostUnitSnapshot : null)).ToArray();

    private async Task<long> StoreIdAsync(CancellationToken ct) =>
        (await AdministrationStore.FindAsync(db, ct))?.Id ?? throw new OperationFailure(503, "single_store_required");

    private async Task<decimal> OutstandingAsync(long storeId, long sourceId, short type, CancellationToken ct)
    {
        var direction = type == ReturnPosting.SaleReturn ? (short)1 : (short)2;
        return await db.DebtItems.AsNoTracking().Where(x => x.StoreId == storeId &&
            x.SourceDocumentId == sourceId && x.Direction == direction).Select(x => (decimal?)x.OutstandingAmount)
            .SingleOrDefaultAsync(ct) ?? 0;
    }

    private IQueryable<Document> Returns(long storeId, short type) =>
        db.Documents.Where(x => x.StoreId == storeId && x.DocType == type);

    private IOrderedQueryable<DocumentLine> LoadLines(long storeId, long id) =>
        db.DocumentLines.Where(x => x.StoreId == storeId && x.DocumentId == id).OrderBy(x => x.LineNo);

    private static async Task<Document> FindAsync(IQueryable<Document> query, long id, CancellationToken ct) =>
        await query.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new OperationFailure(404, "return_not_found");

    private static IQueryable<Document> Search(IQueryable<Document> query, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return query;
        var term = search.Trim();
        return query.Where(x => (x.Number != null && x.Number.Contains(term)) ||
            (x.PartnerNameSnapshot != null && x.PartnerNameSnapshot.Contains(term)));
    }
}
