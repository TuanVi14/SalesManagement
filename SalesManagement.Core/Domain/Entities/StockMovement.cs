namespace SalesManagement.Core.Domain.Entities;

public sealed class StockMovement
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long WarehouseId { get; set; }
    public long ProductId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime PostedAtUtc { get; set; }
    public long? DocumentLineId { get; set; }
    public long? CountLineId { get; set; }
    public long? OpeningLineId { get; set; }
    public short MovementType { get; set; }
    public decimal QuantityDelta { get; set; }
    public decimal ValueDelta { get; set; }
    public decimal? CostUnitSnapshot { get; set; }
    public long? ReversalOfId { get; set; }
    public long UserId { get; set; }
}
