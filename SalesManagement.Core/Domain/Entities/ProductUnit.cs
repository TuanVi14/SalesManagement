namespace SalesManagement.Core.Domain.Entities;

public sealed class ProductUnit
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long ProductId { get; set; }
    public long UnitId { get; set; }
    public decimal FactorToBase { get; set; }
    public string? Barcode { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
