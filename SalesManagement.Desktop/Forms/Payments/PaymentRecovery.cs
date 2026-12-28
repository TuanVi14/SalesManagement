using SalesManagement.Contracts.Payments;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed class PaymentRecovery
{
    internal PaymentPendingPost? Pending { get; set; }
    internal bool NewDraftUnconfirmed { get; set; }
    internal bool HasUnconfirmed => Pending is not null || NewDraftUnconfirmed;
}

internal sealed record PaymentPendingPost(long Id, Guid Key, PostPaymentRequest Request,
    PaymentReview Review, string Confirmation, bool KeyConflict = false);

internal sealed record PaymentReview(IReadOnlyDictionary<long, decimal?> Outstanding, decimal? CashBalance)
{
    internal bool Matches(PaymentReview other) => CashBalance == other.CashBalance &&
        Outstanding.Count == other.Outstanding.Count &&
        Outstanding.All(item => other.Outstanding.TryGetValue(item.Key, out var value) && item.Value == value);
}
