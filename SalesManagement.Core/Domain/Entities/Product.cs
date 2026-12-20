namespace SalesManagement.Core.Domain.Entities;

public sealed class Product
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public long? GroupId { get; set; }
    public string? Type { get; set; }
    public long BaseUnitId { get; set; }
    public decimal DefaultSalePrice { get; set; }
    public decimal? LastPurchasePrice { get; set; }
    public decimal MinStockBase { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
