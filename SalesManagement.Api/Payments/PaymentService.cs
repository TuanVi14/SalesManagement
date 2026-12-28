using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Payments;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Payments;

public sealed class PaymentService(AppDbContext db, PostingTransaction posting, TimeProvider clock)
{
    internal const decimal MaxVnd = 9_999_999_999_999_999_999m;
    internal const int MaxAllocations = 200;
    private const short Draft = 0;
    private const short Posted = 1;
    private const short Receipt = 1;
    private const short Expense = 2;
    private const short ReceiptCounter = 5;
    private const short ExpenseCounter = 6;
    private const short SettlementMovement = 3;

    public Task<PaymentResponse> SaveDraftAsync(long storeId, long userId, PaymentAccess access, long? paymentId,
        PaymentDraftRequest request, CancellationToken ct)
    {
        access.EnsurePurpose(request.Purpose);
        if (paymentId.HasValue)
            RequireVersion(request.ExpectedVersion);
        else if (request.ExpectedVersion is not null)
            throw new OperationFailure(422, "unexpected_row_version", "expectedVersion");

        var note = NormalizeNote(request.Note);
        var allocations = request.Allocations ?? [];
        var now = clock.GetUtcNow();
        CheckDraftValues(request.Purpose, request.PartnerId, request.BusinessDate, request.Amount, note, allocations, now);

        return posting.ExecuteWriteAsync(async () =>
        {
            Payment payment;
            List<PaymentAllocation> existing = [];
            if (paymentId is { } id)
            {
                payment = await FindStandaloneAsync(storeId, id, ct);
                access.EnsurePurpose(payment.Purpose);
                existing = await LoadAllocationsAsync(storeId, id, ct);
                await EnsureAllocationScopeAsync(storeId, access, existing.Select(x => x.DebtItemId).ToArray(), ct);
                RequireDraft(payment, request.ExpectedVersion!);
                if (payment.Purpose != request.Purpose)
                    throw new OperationFailure(422, "payment_purpose_immutable", "purpose");
            }
            else
            {
                payment = new Payment
                {
                    StoreId = storeId, Status = Draft, Purpose = request.Purpose, Direction = Direction(request.Purpose),
                    CreatedByUserId = userId, CreatedAtUtc = now.UtcDateTime
                };
                db.Payments.Add(payment);
            }

            await ValidateReferencesAsync(storeId, request.Purpose, request.PartnerId, request.CashAccountId, ct);
            await ValidateDebtsAsync(storeId, access, request.Purpose, request.PartnerId, request.BusinessDate, allocations, ct);
            payment.PartnerId = request.PartnerId;
            payment.CashAccountId = request.CashAccountId;
            payment.BusinessDate = request.BusinessDate;
            payment.Amount = request.Amount;
            payment.Note = note;
            if (paymentId.HasValue)
            {
                payment.UpdatedByUserId = userId;
                payment.UpdatedAtUtc = now.UtcDateTime;
                // Changes to allocation rows must also advance the payment rowversion.
                db.Entry(payment).Property(x => x.UpdatedAtUtc).IsModified = true;
            }
            else
            {
                await db.SaveChangesAsync(ct);
            }

            ApplyDraftAllocations(payment, existing, allocations);
            await db.SaveChangesAsync(ct);
            return ToResponse(payment, allocations);
        }, ct);
    }

    public async Task<PaymentResponse> PostAsync(long storeId, long userId, PaymentAccess access, long paymentId,
        PostPaymentRequest request, Guid key, CancellationToken ct)
    {
        var expectedVersion = RequireVersion(request.ExpectedVersion);
        // The shared idempotency helper may return a cached result without invoking the write callback.
        var requested = await FindStandaloneAsync(storeId, paymentId, ct, trackChanges: false);
        access.EnsurePurpose(requested.Purpose);
        if (!access.CanAccessAllAllocations)
        {
            var requestedIds = await db.PaymentAllocations.AsNoTracking()
                .Where(x => x.StoreId == storeId && x.PaymentId == paymentId).Select(x => x.DebtItemId).ToArrayAsync(ct);
            await EnsureAllocationScopeAsync(storeId, access, requestedIds, ct);
        }

        return await posting.ExecuteAsync(storeId, userId, "payment.post", key, new { paymentId, expectedVersion },
            async transactionCt =>
            {
                var payment = await FindStandaloneAsync(storeId, paymentId, transactionCt);
                access.EnsurePurpose(payment.Purpose);
                RequireDraft(payment, expectedVersion);

                var allocations = (await LoadAllocationsAsync(storeId, paymentId, transactionCt))
                    .Select(x => new PaymentAllocationRequest(x.DebtItemId, x.Amount)).ToArray();
                var now = clock.GetUtcNow();
                CheckDraftValues(payment.Purpose, payment.PartnerId, payment.BusinessDate, payment.Amount,
                    payment.Note, allocations, now);
                await ValidateReferencesAsync(storeId, payment.Purpose, payment.PartnerId, payment.CashAccountId, transactionCt);
                var debts = await ValidateDebtsAsync(storeId, access, payment.Purpose, payment.PartnerId,
                    payment.BusinessDate, allocations, transactionCt);
                var balance = await db.CashBalances.SingleOrDefaultAsync(x => x.CashAccountId == payment.CashAccountId, transactionCt);
                if (balance?.LastBusinessDate > payment.BusinessDate)
                    throw new OperationFailure(409, "payment_cash_business_date_conflict", "businessDate");

                var receipt = payment.Direction == Receipt;
                var delta = receipt ? payment.Amount : -payment.Amount;
                var newBalance = (balance?.BalanceVnd ?? 0m) + delta;
                if (newBalance < 0)
                    throw new OperationFailure(409, "payment_cash_insufficient", "cashAccountId");
                if (newBalance > MaxVnd)
                    throw new OperationFailure(409, "payment_cash_out_of_range", "cashAccountId");
                if (balance is null)
                {
                    balance = new CashBalance { CashAccountId = payment.CashAccountId };
                    db.CashBalances.Add(balance);
                }

                var utc = now.UtcDateTime;
                balance.BalanceVnd = newBalance;
                balance.LastBusinessDate = payment.BusinessDate;
                foreach (var allocation in allocations)
                {
                    var debt = debts[allocation.DebtItemId];
                    debt.OutstandingAmount -= allocation.Amount;
                    debt.LastBusinessDate = payment.BusinessDate;
                    db.DebtMovements.Add(new DebtMovement
                    {
                        StoreId = storeId, DebtItemId = debt.Id, SourcePaymentId = paymentId, MovementType = SettlementMovement,
                        BusinessDate = payment.BusinessDate, PostedAtUtc = utc, UserId = userId, AmountDelta = -allocation.Amount
                    });
                }
                db.CashMovements.Add(new CashMovement
                {
                    StoreId = storeId, CashAccountId = payment.CashAccountId, PaymentId = paymentId,
                    BusinessDate = payment.BusinessDate, PostedAtUtc = utc, UserId = userId, AmountDelta = delta
                });
                payment.Number = await ReserveNumberAsync(payment, receipt, transactionCt);
                payment.Status = Posted;
                payment.PostedAtUtc = utc;
                payment.PostedByUserId = userId;
                payment.UpdatedAtUtc = utc;
                payment.UpdatedByUserId = userId;
                var correlationId = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId)
                    ? traceId : Guid.NewGuid();
                db.AuditLogs.Add(AdministrationAudit.Create(storeId, userId, "PaymentPosted", "Payment", paymentId,
                    correlationId, utc));
                await db.SaveChangesAsync(transactionCt);
                return ToResponse(payment, allocations);
            }, ct, result => result.Id.ToString(CultureInfo.InvariantCulture));
    }

    private Task<List<PaymentAllocation>> LoadAllocationsAsync(long storeId, long paymentId, CancellationToken ct) =>
        db.PaymentAllocations.Where(x => x.StoreId == storeId && x.PaymentId == paymentId)
            .OrderBy(x => x.DebtItemId).ToListAsync(ct);

    private async Task<Payment> FindStandaloneAsync(long storeId, long paymentId, CancellationToken ct,
        bool trackChanges = true)
    {
        var query = trackChanges ? db.Payments : db.Payments.AsNoTracking();
        return await query.SingleOrDefaultAsync(x => x.StoreId == storeId && x.Id == paymentId &&
            x.SourceDocumentId == null && x.Purpose >= PaymentAccess.SettleAr && x.Purpose <= PaymentAccess.OtherExpense, ct)
            ?? throw new OperationFailure(404, "payment_not_found");
    }

    private async Task ValidateReferencesAsync(long storeId, short purpose, long? partnerId, long cashAccountId,
        CancellationToken ct)
    {
        if (cashAccountId <= 0 || !await db.CashAccounts.AnyAsync(x => x.StoreId == storeId &&
            x.Id == cashAccountId && x.IsActive, ct))
            throw new OperationFailure(422, "invalid_payment_cash_account", "cashAccountId");

        if (partnerId is not null && (partnerId <= 0 || !await db.Partners.AnyAsync(x => x.StoreId == storeId &&
            x.Id == partnerId && x.IsActive && (purpose != PaymentAccess.SettleAr || x.IsCustomer) &&
            (purpose != PaymentAccess.SettleAp || x.IsSupplier), ct)))
            throw new OperationFailure(422, "invalid_payment_partner", "partnerId");
    }

    private async Task<Dictionary<long, DebtItem>> ValidateDebtsAsync(long storeId, PaymentAccess access, short purpose,
        long? partnerId, DateOnly date, IReadOnlyList<PaymentAllocationRequest> allocations, CancellationToken ct)
    {
        if (allocations.Count == 0)
            return [];

        var ids = allocations.Select(x => x.DebtItemId).ToArray();
        await EnsureAllocationScopeAsync(storeId, access, ids, ct);
        var direction = Direction(purpose);
        var debts = await db.DebtItems.Where(x => x.StoreId == storeId && x.PartnerId == partnerId &&
            x.Direction == direction && ids.Contains(x.Id)).OrderBy(x => x.Id).ToDictionaryAsync(x => x.Id, ct);
        if (debts.Count != allocations.Count)
            throw new OperationFailure(422, "invalid_payment_debt_item", "allocations");
        foreach (var allocation in allocations)
        {
            var debt = debts[allocation.DebtItemId];
            if (date < debt.IssueDate || debt.LastBusinessDate > date)
                throw new OperationFailure(409, "payment_debt_business_date_conflict", "businessDate");
            if (allocation.Amount > debt.OutstandingAmount)
                throw new OperationFailure(409, "payment_allocation_exceeds_outstanding", "allocations");
        }
        return debts;
    }

    private async Task EnsureAllocationScopeAsync(long storeId, PaymentAccess access, long[] ids, CancellationToken ct)
    {
        if (access.CanAccessAllAllocations)
            return;
        if (ids.Length == 0)
            throw new OperationFailure(403, "payment_allocation_forbidden", "allocations");

        var allowedCount = await PaymentQueries.SalesDebts(db, storeId).CountAsync(x => ids.Contains(x.Id), ct);
        if (allowedCount != ids.Length)
            throw new OperationFailure(403, "payment_allocation_forbidden", "allocations");
    }

    private static void CheckDraftValues(short purpose, long? partnerId, DateOnly date, decimal amount, string? note,
        IReadOnlyList<PaymentAllocationRequest> allocations, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
        if (date == default || date > today)
            throw new OperationFailure(422, "invalid_business_date", "businessDate");
        if (!IsValidAmount(amount))
            throw new OperationFailure(422, "invalid_payment_amount", "amount");
        if (note?.Length > 1000)
            throw new OperationFailure(422, "value_too_long", "note");

        if (purpose is PaymentAccess.OtherIncome or PaymentAccess.OtherExpense)
        {
            if (note is null)
                throw new OperationFailure(422, "payment_note_required", "note");
            if (allocations.Count != 0)
                throw new OperationFailure(422, "payment_allocations_not_allowed", "allocations");
            return;
        }

        if (partnerId is null or <= 0)
            throw new OperationFailure(422, "invalid_payment_partner", "partnerId");
        if (allocations.Count is 0 or > MaxAllocations ||
            allocations.Any(x => x is null || x.DebtItemId <= 0 || !IsValidAmount(x.Amount)) ||
            allocations.Select(x => x.DebtItemId).Distinct().Count() != allocations.Count)
            throw new OperationFailure(422, "invalid_payment_allocations", "allocations");
        if (allocations.Sum(x => x.Amount) != amount)
            throw new OperationFailure(422, "payment_allocations_total_mismatch", "allocations");
    }

    internal static bool IsValidAmount(decimal amount) =>
        amount is > 0 and <= MaxVnd && decimal.Truncate(amount) == amount;

    private void ApplyDraftAllocations(Payment payment, List<PaymentAllocation> existing,
        IReadOnlyList<PaymentAllocationRequest> allocations)
    {
        var desired = allocations.ToDictionary(x => x.DebtItemId, x => x.Amount);
        foreach (var previous in existing)
        {
            if (desired.Remove(previous.DebtItemId, out var amount))
                previous.Amount = amount;
            else
                db.PaymentAllocations.Remove(previous);
        }
        foreach (var (debtId, amount) in desired)
        {
            db.PaymentAllocations.Add(new PaymentAllocation
            {
                StoreId = payment.StoreId, PaymentId = payment.Id, DebtItemId = debtId, Amount = amount
            });
        }
    }

    private async Task<string> ReserveNumberAsync(Payment payment, bool receipt, CancellationToken ct)
    {
        var type = receipt ? ReceiptCounter : ExpenseCounter;
        var year = (short)payment.BusinessDate.Year;
        var counter = await db.DocumentCounters.FindAsync([payment.StoreId, type, year], ct);
        if (counter is null)
        {
            counter = new DocumentCounter { StoreId = payment.StoreId, DocType = type, BusinessYear = year };
            db.DocumentCounters.Add(counter);
        }
        var sequence = counter.NextNumber;
        if (sequence == long.MaxValue)
            throw new OperationFailure(409, "payment_number_exhausted", "businessDate");
        counter.NextNumber++;
        return FormattableString.Invariant($"{(receipt ? "PT" : "PC")}-{year:D4}-{sequence:D6}");
    }

    private static byte[] RequireVersion(byte[]? version) => version is { Length: 8 } ? version :
        throw new OperationFailure(422, "invalid_row_version", "expectedVersion");

    private static void RequireDraft(Payment payment, byte[] version)
    {
        if (payment.Status != Draft)
            throw new OperationFailure(409, "payment_not_draft", "status");
        if (!version.AsSpan().SequenceEqual(payment.RowVersion))
            throw new OperationFailure(409, "stale_row_version", "expectedVersion");
    }

    private static string? NormalizeNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    private static short Direction(short purpose) =>
        purpose is PaymentAccess.SettleAr or PaymentAccess.OtherIncome ? Receipt : Expense;

    internal static PaymentResponse ToResponse(Payment payment, IReadOnlyList<PaymentAllocationRequest> allocations) =>
        new(payment.Id, payment.Number, payment.Status, payment.Direction, payment.Purpose, payment.PartnerId,
            payment.CashAccountId, payment.BusinessDate, payment.Amount, payment.Note, payment.RowVersion,
            allocations.OrderBy(x => x.DebtItemId).ToArray());
}
