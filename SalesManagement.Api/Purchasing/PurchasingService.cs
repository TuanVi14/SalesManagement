using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Purchasing;

public sealed partial class PurchasingService(AppDbContext db, PostingTransaction posting, TimeProvider clock)
{
    private const short PurchaseType = 2;
    private const short PurchasePaymentPurpose = 6;
    private const short CashOut = 2;
    private const short Posted = 1;
    private const string PostOperation = "purchase-post";
    private const string SearchCollation = "Vietnamese_100_CI_AS";

    public async Task<PagedResult<PurchaseDocumentResponse>> ListAsync(int page, int pageSize, string? search, short? status,
        DateOnly? fromDate, DateOnly? toDate, long? partnerId, CancellationToken ct)
    {
        if (fromDate > toDate)
            throw Invalid("toDate", "invalid_purchase_date_range");

        var storeId = await RequireStoreAsync(ct);
        var query = Documents(storeId).AsNoTracking();
        if (Clean(search) is { } term)
            query = query.Where(x => (x.Number != null && EF.Functions.Collate(x.Number, SearchCollation).Contains(term)) ||
                (x.PartnerNameSnapshot != null && EF.Functions.Collate(x.PartnerNameSnapshot, SearchCollation).Contains(term)) ||
                db.Partners.Any(partner => partner.StoreId == storeId && partner.Id == x.PartnerId &&
                    EF.Functions.Collate(partner.Code, SearchCollation).Contains(term)));
        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);
        if (fromDate.HasValue)
            query = query.Where(x => x.BusinessDate >= fromDate.Value);
        if (toDate.HasValue)
            query = query.Where(x => x.BusinessDate <= toDate.Value);
        if (partnerId.HasValue)
            query = query.Where(x => x.PartnerId == partnerId.Value);

        var count = await query.LongCountAsync(ct);
        var documents = await query.OrderByDescending(x => x.BusinessDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var ids = documents.Select(x => x.Id).ToArray();
        var payments = await PurchasePayments(storeId).AsNoTracking().Where(x => x.SourceDocumentId.HasValue &&
            ids.Contains(x.SourceDocumentId.Value)).ToDictionaryAsync(x => x.SourceDocumentId!.Value, ct);
        return new PagedResult<PurchaseDocumentResponse>(documents.Select(x =>
            ToResponse(x, [], payments.GetValueOrDefault(x.Id))).ToArray(), page, pageSize, count);
    }

    public async Task<PurchaseDocumentResponse> GetAsync(long id, CancellationToken ct)
    {
        var storeId = await RequireStoreAsync(ct);
        var document = await FindAsync(storeId, id, ct);
        var lines = await ReadLinesAsync(storeId, id, ct);
        var payment = await ReadPaymentAsync(storeId, id, ct);
        return ToResponse(document, lines, payment);
    }

    public Task<PurchaseDocumentResponse> CreateAsync(PurchaseDraftRequest input, long actorId, CancellationToken ct) =>
        SaveDraftAsync(null, input, actorId, ct);

    public Task<PurchaseDocumentResponse> UpdateAsync(long id, PurchaseDraftRequest input, long actorId, CancellationToken ct) =>
        SaveDraftAsync(id, input, actorId, ct);

    private async Task<PurchaseDocumentResponse> SaveDraftAsync(long? id, PurchaseDraftRequest input, long actorId, CancellationToken ct)
    {
        var storeId = await RequireStoreAsync(ct);
        return await posting.ExecuteWriteAsync(async () =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            Document document;
            if (id is { } existingId)
            {
                document = await FindAsync(storeId, existingId, ct);
                CheckDraftVersion(document, input.ExpectedVersion);
                db.Documents.Attach(document);
                db.Entry(document).Property(x => x.RowVersion).OriginalValue = input.ExpectedVersion!;
            }
            else
            {
                document = new Document { StoreId = storeId, DocType = PurchaseType, CreatedBy = actorId, CreatedAtUtc = now };
            }

            var draft = await PrepareDraftAsync(storeId, input, ct);
            document.BusinessDate = input.BusinessDate;
            document.PartnerId = draft.Supplier.Id;
            document.PartnerNameSnapshot = draft.Supplier.FullName;
            document.PartnerAddressSnapshot = draft.Supplier.Address;
            document.DueDate = input.DueDate;
            document.Note = Clean(input.Note);
            document.Subtotal = draft.Subtotal;
            document.DiscountAmount = draft.Discount;
            document.Total = draft.Total;
            document.PaidAtPosting = input.PaidAmount;

            if (id.HasValue)
            {
                document.UpdatedAtUtc = now;
                document.UpdatedByUserId = actorId;
                db.Entry(document).Property(x => x.UpdatedAtUtc).IsModified = true;
                var priorLines = await ReadLinesAsync(storeId, document.Id, ct);
                db.DocumentLines.RemoveRange(priorLines);
            }
            else
            {
                db.Documents.Add(document);
            }

            await db.SaveChangesAsync(ct);
            foreach (var line in draft.Lines)
                line.DocumentId = document.Id;
            db.DocumentLines.AddRange(draft.Lines);
            var payment = await SaveDraftPaymentAsync(document, input.CashAccountId, actorId, now, ct);
            await db.SaveChangesAsync(ct);
            return ToResponse(document, draft.Lines, payment);
        }, ct);
    }

    private async Task<Payment?> SaveDraftPaymentAsync(Document document, long? cashAccountId, long actorId,
        DateTime now, CancellationToken ct)
    {
        var payment = await PurchasePayments(document.StoreId).SingleOrDefaultAsync(x => x.SourceDocumentId == document.Id, ct);
        if (payment is { Status: not 0 })
            throw Conflict("cashAccountId", "purchase_payment_not_draft");
        if (document.PaidAtPosting == 0)
        {
            if (payment is not null)
                db.Payments.Remove(payment);
            return null;
        }

        if (payment is null)
        {
            payment = new Payment
            {
                StoreId = document.StoreId, Direction = CashOut, Purpose = PurchasePaymentPurpose, SourceDocumentId = document.Id,
                CreatedAtUtc = now, CreatedByUserId = actorId
            };
            db.Payments.Add(payment);
        }
        else
        {
            payment.UpdatedAtUtc = now;
            payment.UpdatedByUserId = actorId;
        }

        payment.PartnerId = document.PartnerId;
        payment.CashAccountId = cashAccountId!.Value;
        payment.BusinessDate = document.BusinessDate;
        payment.Amount = document.PaidAtPosting;
        return payment;
    }

    private static void CheckDraftVersion(Document document, byte[]? expectedVersion)
    {
        if (expectedVersion is not { Length: 8 })
            throw Invalid("expectedVersion", "invalid_row_version");
        if (document.Status != 0)
            throw Conflict("status", "purchase_document_not_draft");
        if (!expectedVersion.AsSpan().SequenceEqual(document.RowVersion))
            throw Conflict("expectedVersion", "stale_row_version");
    }

    private async Task<long> RequireStoreAsync(CancellationToken ct) =>
        (await AdministrationStore.FindAsync(db, ct))?.Id ?? throw new OperationFailure(503, "single_store_required");

    private IQueryable<Document> Documents(long storeId) =>
        db.Documents.Where(x => x.StoreId == storeId && x.DocType == PurchaseType);

    private IQueryable<Payment> PurchasePayments(long storeId) =>
        db.Payments.Where(x => x.StoreId == storeId && x.Purpose == PurchasePaymentPurpose);

    private async Task<Document> FindAsync(long storeId, long id, CancellationToken ct) =>
        await Documents(storeId).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new OperationFailure(404, "purchase_document_not_found");

    private Task<List<DocumentLine>> ReadLinesAsync(long storeId, long id, CancellationToken ct) =>
        db.DocumentLines.AsNoTracking().Where(x => x.StoreId == storeId && x.DocumentId == id)
            .OrderBy(x => x.LineNo).ToListAsync(ct);

    private Task<Payment?> ReadPaymentAsync(long storeId, long id, CancellationToken ct) =>
        PurchasePayments(storeId).AsNoTracking().SingleOrDefaultAsync(x => x.SourceDocumentId == id, ct);

    private static PurchaseDocumentResponse ToResponse(Document document, IReadOnlyList<DocumentLine> lines, Payment? payment) =>
        new(document.Id, document.Number, document.Status, document.BusinessDate, document.PartnerId.GetValueOrDefault(),
            document.PartnerNameSnapshot, document.DueDate, document.Note, document.Subtotal, document.DiscountAmount, document.Total,
            document.PaidAtPosting, document.Total - document.PaidAtPosting, payment?.CashAccountId, payment?.Number,
            document.RowVersion, DateTime.SpecifyKind(document.CreatedAtUtc, DateTimeKind.Utc),
            document.PostedAtUtc is { } posted ? DateTime.SpecifyKind(posted, DateTimeKind.Utc) : null,
            lines.Select(line => new PurchaseLineResponse(line.Id, line.LineNo, line.ProductId, line.ProductCodeSnapshot,
                line.ProductNameSnapshot, line.WarehouseId, line.UnitId, line.UnitNameSnapshot, line.QuantityEntered,
                line.FactorSnapshot, line.QuantityBase, line.UnitPrice, line.IsPromotion, line.GrossAmount,
                line.AllocatedDiscount, line.NetAmount)).ToArray());
}
