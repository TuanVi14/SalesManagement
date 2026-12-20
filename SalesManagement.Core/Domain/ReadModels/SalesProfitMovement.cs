namespace SalesManagement.Core.Domain.ReadModels;

public sealed class SalesProfitMovement
{
    public long StoreId { get; init; }
    public long DocumentId { get; init; }
    public long DocumentLineId { get; init; }
    public long? PartnerId { get; init; }
    public long ProductId { get; init; }
    public long WarehouseId { get; init; }
    public DateOnly? BusinessDate { get; init; }
    public decimal NetRevenue { get; init; }
    public decimal? CostOfGoodsSold { get; init; }
    public bool IsReversal { get; init; }
}
