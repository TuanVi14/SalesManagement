namespace SalesManagement.Core.Domain.Entities;

public sealed class DebtMovement
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long DebtItemId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime PostedAtUtc { get; set; }
    public decimal AmountDelta { get; set; }
    public long? SourceDocumentId { get; set; }
    public long? SourcePaymentId { get; set; }
    public long? SourceOpeningLineId { get; set; }
    public short MovementType { get; set; }
    public long? ReversalOfId { get; set; }
    public long UserId { get; set; }
}
