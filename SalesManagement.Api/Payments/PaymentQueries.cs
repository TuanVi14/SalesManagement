using System.Data;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Payments;

public sealed class PaymentQueries(AppDbContext db, TimeProvider clock)
{
    public async Task<PagedResult<PaymentSummary>> ListAsync(long storeId, PaymentAccess access, short? purpose,
        short? status, long? partnerId, long? cashAccountId, DateOnly? fromDate, DateOnly? toDate, string? search,
        int page, int pageSize, CancellationToken ct)
    {
        if (fromDate > toDate)
            throw new OperationFailure(422, "invalid_date_range", "fromDate");
        if (purpose is { } kind)
            access.EnsurePurpose(kind);
        var query = VisiblePayments(storeId, access);
        if (purpose.HasValue) query = query.Where(x => x.Purpose == purpose);
        if (status.HasValue) query = query.Where(x => x.Status == status);
        if (partnerId.HasValue) query = query.Where(x => x.PartnerId == partnerId);
        if (cashAccountId.HasValue) query = query.Where(x => x.CashAccountId == cashAccountId);
        if (fromDate.HasValue) query = query.Where(x => x.BusinessDate >= fromDate);
        if (toDate.HasValue) query = query.Where(x => x.BusinessDate <= toDate);
        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(x => (x.Number != null && x.Number.Contains(search)) ||
                (x.Note != null && x.Note.Contains(search)));
        }
        return await PageAsync(query.OrderByDescending(x => x.BusinessDate).ThenByDescending(x => x.Id)
            .Select(x => new PaymentSummary(x.Id, x.Number, x.Status, x.Direction, x.Purpose, x.PartnerId,
                x.CashAccountId, x.BusinessDate, x.Amount, x.Note)), page, pageSize, ct);
    }

    public async Task<PaymentResponse> GetAsync(long storeId, PaymentAccess access, long id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var payment = await VisiblePayments(storeId, access).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new OperationFailure(404, "payment_not_found");
        var allocations = await db.PaymentAllocations.AsNoTracking()
            .Where(x => x.StoreId == storeId && x.PaymentId == id).OrderBy(x => x.DebtItemId)
            .Select(x => new PaymentAllocationRequest(x.DebtItemId, x.Amount)).ToArrayAsync(ct);
        await transaction.CommitAsync(ct);
        return PaymentService.ToResponse(payment, allocations);
    }

    public async Task<PagedResult<OpenDebtResponse>> ListOpenDebtsAsync(long storeId, PaymentAccess access,
        long partnerId, short direction, int page, int pageSize, CancellationToken ct)
    {
        var query = await OpenDebtsAsync(storeId, access, partnerId, direction, ct);
        return await PageAsync(query.OrderBy(x => x.IssueDate).ThenBy(x => x.Id)
            .Select(x => new OpenDebtResponse(x.Id, x.PartnerId, x.Direction, x.IssueDate, x.DueDate,
                x.SourceDocumentId, x.SourceOpeningLineId, x.OutstandingAmount)), page, pageSize, ct);
    }

    public async Task<PaymentAllocationSuggestion> SuggestAsync(long storeId, PaymentAccess access, long partnerId,
        short direction, decimal amount, DateOnly? businessDate, CancellationToken ct)
    {
        if (!PaymentService.IsValidAmount(amount))
            throw new OperationFailure(422, "invalid_payment_amount", "amount");
        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
        var date = businessDate ?? today;
        if (date == default || date > today)
            throw new OperationFailure(422, "invalid_business_date", "businessDate");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var debts = (await OpenDebtsAsync(storeId, access, partnerId, direction, ct))
            .Where(x => x.IssueDate <= date && (x.LastBusinessDate == null || x.LastBusinessDate <= date));
        var outstanding = await debts.SumAsync(x => x.OutstandingAmount, ct);
        if (outstanding < amount)
            throw new OperationFailure(422, "payment_amount_exceeds_outstanding", "amount");
        var oldest = await debts.OrderBy(x => x.IssueDate).ThenBy(x => x.Id).Take(PaymentService.MaxAllocations)
            .Select(x => new { x.Id, x.OutstandingAmount }).ToListAsync(ct);
        var remaining = amount;
        var allocations = new List<PaymentAllocationRequest>();
        foreach (var debt in oldest)
        {
            var allocated = Math.Min(remaining, debt.OutstandingAmount);
            allocations.Add(new PaymentAllocationRequest(debt.Id, allocated));
            remaining -= allocated;
            if (remaining == 0)
                break;
        }
        if (remaining != 0)
            throw new OperationFailure(422, "payment_allocation_limit", "amount");
        await transaction.CommitAsync(ct);
        return new PaymentAllocationSuggestion(partnerId, direction, amount, outstanding, allocations);
    }

    private IQueryable<Payment> VisiblePayments(long storeId, PaymentAccess access)
    {
        var allowed = access.AllowedPurposes;
        var query = db.Payments.AsNoTracking().Where(x => x.StoreId == storeId &&
            x.SourceDocumentId == null && allowed.Contains(x.Purpose));
        if (access.CanAccessAllAllocations)
            return query;

        var salesDebtIds = SalesDebts(db, storeId).Select(x => x.Id);
        return query.Where(payment =>
            db.PaymentAllocations.Any(a => a.StoreId == storeId && a.PaymentId == payment.Id) &&
            !db.PaymentAllocations.Any(a => a.StoreId == storeId && a.PaymentId == payment.Id &&
                !salesDebtIds.Contains(a.DebtItemId)));
    }

    internal static IQueryable<DebtItem> SalesDebts(AppDbContext db, long storeId) =>
        db.DebtItems.AsNoTracking().Where(x => x.StoreId == storeId && x.Direction == 1 &&
            db.Documents.Any(doc => doc.StoreId == storeId && doc.Id == x.SourceDocumentId &&
                doc.DocType == PaymentAccess.SaleDocument && doc.Status == 1 && doc.PartnerId == x.PartnerId));

    private async Task<IQueryable<DebtItem>> OpenDebtsAsync(long storeId, PaymentAccess access, long partnerId,
        short direction, CancellationToken ct)
    {
        access.EnsurePurpose(direction switch
        {
            1 => PaymentAccess.SettleAr,
            2 => PaymentAccess.SettleAp,
            _ => throw new OperationFailure(422, "invalid_debt_direction", "direction")
        });
        if (!await db.Partners.AnyAsync(x => x.StoreId == storeId && x.Id == partnerId && x.IsActive &&
            (direction == 1 ? x.IsCustomer : x.IsSupplier), ct))
            throw new OperationFailure(422, "invalid_payment_partner", "partnerId");
        var eligible = access.CanAccessAllAllocations ? db.DebtItems.AsNoTracking() : SalesDebts(db, storeId);
        return eligible.Where(x => x.StoreId == storeId && x.Direction == direction && x.PartnerId == partnerId &&
            x.OutstandingAmount > 0);
    }

    private async Task<PagedResult<T>> PageAsync<T>(IQueryable<T> query, int page, int pageSize, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var count = await query.LongCountAsync(ct);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new PagedResult<T>(items, page, pageSize, count);
    }
}
