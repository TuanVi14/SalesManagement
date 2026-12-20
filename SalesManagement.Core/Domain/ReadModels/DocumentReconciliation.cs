namespace SalesManagement.Core.Domain.ReadModels;

public sealed class DocumentReconciliation
{
    public long DocumentId { get; init; }
    public long StoreId { get; init; }
    public string? Number { get; init; }
    public short Status { get; init; }
    public decimal Subtotal { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal Total { get; init; }
    public decimal LineGross { get; init; }
    public decimal LineDiscount { get; init; }
    public decimal LineNet { get; init; }
    public decimal TotalDifference { get; init; }
}
