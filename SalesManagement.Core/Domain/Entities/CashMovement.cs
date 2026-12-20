namespace SalesManagement.Core.Domain.Entities;

public sealed class CashMovement
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long CashAccountId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime PostedAtUtc { get; set; }
    public decimal AmountDelta { get; set; }
    public long? PaymentId { get; set; }
    public long? OpeningLineId { get; set; }
    public long? ReversalOfId { get; set; }
    public long UserId { get; set; }
}
