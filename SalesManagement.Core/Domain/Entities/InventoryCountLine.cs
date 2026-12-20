namespace SalesManagement.Core.Domain.Entities;

public sealed class InventoryCountLine
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long CountId { get; set; }
    public long ProductId { get; set; }
    public decimal ExpectedQuantityBase { get; set; }
    public byte[]? ExpectedVersion { get; set; }
    public decimal CountedQuantityBase { get; set; }
    public decimal? AdjustmentCost { get; set; }
    public string Reason { get; set; } = null!;
    public decimal? DeltaQuantity { get; set; }
}
