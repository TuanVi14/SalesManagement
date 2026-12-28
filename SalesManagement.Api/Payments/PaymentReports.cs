using System.Data;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Payments;

public sealed class PaymentReports(AppDbContext db)
{
    public async Task<PagedResult<DebtSummaryLine>> DebtSummaryAsync(DateOnly fromDate, DateOnly toDate,
        long? partnerId, short? direction, int page, int pageSize, CancellationToken ct)
    {
        ValidatePeriod(fromDate, toDate);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var storeId = await RequireStoreAsync(ct);
        var groups = DebtRows(storeId, partnerId, direction, null)
            .Where(x => x.BusinessDate <= toDate)
            .GroupBy(x => new { x.PartnerId, x.Direction });
        var count = await groups.Select(x => x.Key).LongCountAsync(ct);
        var balances = await groups.Select(group => new
            {
                group.Key.PartnerId,
                group.Key.Direction,
                Opening = group.Sum(x => x.BusinessDate < fromDate ? x.AmountDelta : 0),
                Increase = group.Sum(x => x.BusinessDate >= fromDate && x.AmountDelta > 0 ? x.AmountDelta : 0),
                Decrease = group.Sum(x => x.BusinessDate >= fromDate && x.AmountDelta < 0 ? -x.AmountDelta : 0)
            })
            .OrderBy(x => x.PartnerId).ThenBy(x => x.Direction)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new PagedResult<DebtSummaryLine>(balances.Select(x => new DebtSummaryLine(x.PartnerId,
            x.Direction, BuildTotals(x.Opening, x.Increase, x.Decrease))).ToArray(), page, pageSize, count);
    }

    public async Task<PeriodLedger<DebtLedgerLine>> DebtLedgerAsync(DateOnly fromDate, DateOnly toDate,
        long? partnerId, short direction, long? debtItemId, int page, int pageSize, CancellationToken ct)
    {
        ValidatePeriod(fromDate, toDate);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var storeId = await RequireStoreAsync(ct);
        var rows = DebtRows(storeId, partnerId, direction, debtItemId).Where(x => x.BusinessDate <= toDate);
        var totals = await SumAsync(rows.Select(x =>
            new MovementAmount { BusinessDate = x.BusinessDate, AmountDelta = x.AmountDelta }), fromDate, ct);
        var period = rows.Where(x => x.BusinessDate >= fromDate);
        var count = await period.LongCountAsync(ct);
        var items = await period.OrderBy(x => x.BusinessDate).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new DebtLedgerLine(x.Id, x.DebtItemId, x.PartnerId, x.Direction, x.BusinessDate,
                x.AmountDelta, x.MovementType, x.SourceDocumentId, x.SourcePaymentId, x.SourceOpeningLineId, x.ReversalOfId))
            .ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new PeriodLedger<DebtLedgerLine>(fromDate, toDate, totals, new(items, page, pageSize, count));
    }

    public async Task<PeriodLedger<CashLedgerLine>> CashLedgerAsync(DateOnly fromDate, DateOnly toDate,
        long? cashAccountId, short? method, short? purpose, long? partnerId, string? search,
        int page, int pageSize, CancellationToken ct)
    {
        ValidatePeriod(fromDate, toDate);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var storeId = await RequireStoreAsync(ct);
        var rows =
            from movement in db.CashMovements.AsNoTracking()
            join account in db.CashAccounts.AsNoTracking()
                on new { movement.StoreId, Id = movement.CashAccountId } equals new { account.StoreId, account.Id }
            join payment in db.Payments.AsNoTracking()
                on new { movement.StoreId, Id = movement.PaymentId } equals new { payment.StoreId, Id = (long?)payment.Id }
                into payments
            from payment in payments.DefaultIfEmpty()
            where movement.StoreId == storeId && movement.BusinessDate <= toDate
            select new
            {
                Movement = movement,
                account.Method,
                PaymentNumber = payment == null ? null : payment.Number,
                Purpose = payment == null ? (short?)null : payment.Purpose,
                PartnerId = payment == null ? null : payment.PartnerId,
                Note = payment == null ? null : payment.Note,
                SourceDocumentId = payment == null ? null : payment.SourceDocumentId
            };
        if (cashAccountId is { } accountFilter)
            rows = rows.Where(x => x.Movement.CashAccountId == accountFilter);
        if (method is { } methodFilter)
            rows = rows.Where(x => x.Method == methodFilter);
        if (purpose is { } purposeFilter)
            rows = rows.Where(x => x.Purpose == purposeFilter);
        if (partnerId is { } partnerFilter)
            rows = rows.Where(x => x.PartnerId == partnerFilter);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            rows = rows.Where(x => x.Note != null && x.Note.Contains(term));
        }

        var totals = await SumAsync(rows.Select(x =>
            new MovementAmount { BusinessDate = x.Movement.BusinessDate, AmountDelta = x.Movement.AmountDelta }), fromDate, ct);
        var period = rows.Where(x => x.Movement.BusinessDate >= fromDate);
        var count = await period.LongCountAsync(ct);
        var items = await period.OrderBy(x => x.Movement.BusinessDate).ThenBy(x => x.Movement.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new CashLedgerLine(x.Movement.Id, x.Movement.CashAccountId, x.Method, x.Movement.BusinessDate,
                x.Movement.AmountDelta, x.Movement.PaymentId, x.PaymentNumber, x.Purpose, x.PartnerId, x.Note,
                x.SourceDocumentId, x.Movement.OpeningLineId, x.Movement.ReversalOfId)).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new PeriodLedger<CashLedgerLine>(fromDate, toDate, totals, new(items, page, pageSize, count));
    }

    private IQueryable<DebtRow> DebtRows(long storeId, long? partnerId, short? direction, long? debtItemId)
    {
        var rows =
            from movement in db.DebtMovements.AsNoTracking()
            join item in db.DebtItems.AsNoTracking()
                on new { movement.StoreId, Id = movement.DebtItemId } equals new { item.StoreId, item.Id }
            where movement.StoreId == storeId
            select new DebtRow
            {
                Id = movement.Id, DebtItemId = item.Id, PartnerId = item.PartnerId, Direction = item.Direction,
                BusinessDate = movement.BusinessDate, AmountDelta = movement.AmountDelta, MovementType = movement.MovementType,
                SourceDocumentId = movement.SourceDocumentId, SourcePaymentId = movement.SourcePaymentId,
                SourceOpeningLineId = movement.SourceOpeningLineId, ReversalOfId = movement.ReversalOfId
            };
        if (partnerId is { } partnerFilter)
            rows = rows.Where(x => x.PartnerId == partnerFilter);
        if (direction is { } directionFilter)
            rows = rows.Where(x => x.Direction == directionFilter);
        if (debtItemId is { } debtItemFilter)
            rows = rows.Where(x => x.DebtItemId == debtItemFilter);
        return rows;
    }

    private async Task<long> RequireStoreAsync(CancellationToken ct) =>
        (await AdministrationStore.FindAsync(db, ct))?.Id ?? throw new OperationFailure(503, "single_store_required");

    private static async Task<LedgerTotals> SumAsync(IQueryable<MovementAmount> rows, DateOnly fromDate, CancellationToken ct)
    {
        var totals = await rows.GroupBy(_ => 1).Select(group => new
        {
            Opening = group.Sum(x => x.BusinessDate < fromDate ? x.AmountDelta : 0),
            Increase = group.Sum(x => x.BusinessDate >= fromDate && x.AmountDelta > 0 ? x.AmountDelta : 0),
            Decrease = group.Sum(x => x.BusinessDate >= fromDate && x.AmountDelta < 0 ? -x.AmountDelta : 0)
        }).SingleOrDefaultAsync(ct);
        return totals is null ? new LedgerTotals(0, 0, 0, 0) : BuildTotals(totals.Opening, totals.Increase, totals.Decrease);
    }

    private static LedgerTotals BuildTotals(decimal opening, decimal increase, decimal decrease) =>
        new(opening, increase, decrease, opening + increase - decrease);

    private static void ValidatePeriod(DateOnly fromDate, DateOnly toDate)
    {
        if (fromDate == default)
            throw new OperationFailure(422, "invalid_date_range", "fromDate");
        if (toDate < fromDate)
            throw new OperationFailure(422, "invalid_date_range", "toDate");
    }

    private sealed class MovementAmount
    {
        public DateOnly BusinessDate { get; init; }
        public decimal AmountDelta { get; init; }
    }

    private sealed class DebtRow
    {
        public long Id { get; init; }
        public long DebtItemId { get; init; }
        public long PartnerId { get; init; }
        public short Direction { get; init; }
        public DateOnly BusinessDate { get; init; }
        public decimal AmountDelta { get; init; }
        public short MovementType { get; init; }
        public long? SourceDocumentId { get; init; }
        public long? SourcePaymentId { get; init; }
        public long? SourceOpeningLineId { get; init; }
        public long? ReversalOfId { get; init; }
    }
}
