namespace SalesManagement.Core.Domain.Entities;

public sealed class StockBalance
{
    public long StoreId { get; set; }
    public long WarehouseId { get; set; }
    public long ProductId { get; set; }
    public decimal QuantityBase { get; set; }
    public decimal ValueVnd { get; set; }
    public DateOnly? LastBusinessDate { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
