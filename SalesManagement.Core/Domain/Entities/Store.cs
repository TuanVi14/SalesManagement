namespace SalesManagement.Core.Domain.Entities;

public sealed class Store
{
    public long Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string Currency { get; set; } = "VND";
    public string TimeZone { get; set; } = "SE Asia Standard Time";
    public long? DefaultWarehouseId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
