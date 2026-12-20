namespace SalesManagement.Core.Domain.Entities;

public sealed class PaymentAllocation
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long PaymentId { get; set; }
    public long DebtItemId { get; set; }
    public decimal Amount { get; set; }
}
