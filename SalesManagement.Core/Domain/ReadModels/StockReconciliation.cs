namespace SalesManagement.Core.Domain.ReadModels;

public sealed class StockReconciliation
{
    public long StoreId { get; init; }
    public long WarehouseId { get; init; }
    public long ProductId { get; init; }
    public decimal QuantityBase { get; init; }
    public decimal ValueVnd { get; init; }
    public decimal LedgerQuantity { get; init; }
    public decimal LedgerValue { get; init; }
    public decimal QuantityDifference { get; init; }
    public decimal ValueDifference { get; init; }
}
