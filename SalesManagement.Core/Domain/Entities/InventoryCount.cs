namespace SalesManagement.Core.Domain.Entities;

public sealed class InventoryCount
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long WarehouseId { get; set; }
    public string? Number { get; set; }
    public DateOnly BusinessDate { get; set; }
    public short Status { get; set; }
    public string? Note { get; set; }
    public long CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public long? ApprovedBy { get; set; }
    public DateTime? PostedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
