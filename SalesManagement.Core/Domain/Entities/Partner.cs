namespace SalesManagement.Core.Domain.Entities;

public sealed class Partner
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public string Code { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public string? ShortName { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Region { get; set; }
    public long? GroupId { get; set; }
    public bool IsCustomer { get; set; }
    public bool IsSupplier { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
