using SalesManagement.Api.Opening;

namespace SalesManagement.Api.Payments;

public sealed record PaymentAccess(bool CanReceive, bool CanExpense, bool IsAdmin)
{
    public const short SettleAr = 1;
    public const short SettleAp = 2;
    public const short OtherIncome = 3;
    public const short OtherExpense = 4;
    public const short SaleDocument = 1;

    public bool CanAccessAllAllocations => IsAdmin;

    internal short[] AllowedPurposes =>
        IsAdmin ? (CanReceive, CanExpense) switch
        {
            (true, true) => [SettleAr, SettleAp, OtherIncome, OtherExpense],
            (true, false) => [SettleAr, OtherIncome],
            (false, true) => [SettleAp, OtherExpense],
            _ => []
        } : CanReceive ? [SettleAr] : [];

    public void EnsurePurpose(short purpose)
    {
        if (purpose is < SettleAr or > OtherExpense)
            throw new OperationFailure(422, "invalid_payment_purpose", "purpose");
        if (!AllowedPurposes.Contains(purpose))
            throw new OperationFailure(403, "payment_purpose_forbidden");
    }
}
