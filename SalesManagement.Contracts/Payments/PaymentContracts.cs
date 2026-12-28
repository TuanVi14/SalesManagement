using SalesManagement.Contracts.Common;

namespace SalesManagement.Contracts.Payments;

public sealed record PaymentAllocationRequest(long DebtItemId, decimal Amount);

public sealed record PaymentDraftRequest(short Purpose, long? PartnerId, long CashAccountId, DateOnly BusinessDate,
    decimal Amount, string? Note, IReadOnlyList<PaymentAllocationRequest>? Allocations, byte[]? ExpectedVersion = null);

public sealed record PostPaymentRequest(byte[] ExpectedVersion);

public sealed record PaymentResponse(long Id, string? Number, short Status, short Direction, short Purpose,
    long? PartnerId, long CashAccountId, DateOnly BusinessDate, decimal Amount, string? Note, byte[] RowVersion,
    IReadOnlyList<PaymentAllocationRequest> Allocations);

public sealed record PaymentSummary(long Id, string? Number, short Status, short Direction, short Purpose,
    long? PartnerId, long CashAccountId, DateOnly BusinessDate, decimal Amount, string? Note);

public sealed record OpenDebtResponse(long Id, long PartnerId, short Direction, DateOnly IssueDate, DateOnly? DueDate,
    long? SourceDocumentId, long? SourceOpeningLineId, decimal OutstandingAmount);

public sealed record PaymentAllocationSuggestion(long PartnerId, short Direction, decimal Amount, decimal OutstandingAmount,
    IReadOnlyList<PaymentAllocationRequest> Allocations);

public sealed record LedgerTotals(decimal Opening, decimal Increase, decimal Decrease, decimal Closing);

public sealed record DebtLedgerLine(long Id, long DebtItemId, long PartnerId, short Direction, DateOnly BusinessDate,
    decimal AmountDelta, short MovementType, long? SourceDocumentId, long? SourcePaymentId, long? SourceOpeningLineId, long? ReversalOfId);

public sealed record DebtSummaryLine(long PartnerId, short Direction, LedgerTotals Totals);

public sealed record CashLedgerLine(long Id, long CashAccountId, short Method, DateOnly BusinessDate, decimal AmountDelta,
    long? PaymentId, string? PaymentNumber, short? Purpose, long? PartnerId, string? Note, long? SourceDocumentId,
    long? OpeningLineId, long? ReversalOfId);

public sealed record PeriodLedger<T>(DateOnly FromDate, DateOnly ToDate, LedgerTotals Totals, PagedResult<T> Movements);
