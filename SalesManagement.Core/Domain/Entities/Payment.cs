namespace SalesManagement.Core.Domain.Entities;

public sealed class Payment
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public string? Number { get; set; }
    public short Status { get; set; }
    public short Direction { get; set; }
    public short Purpose { get; set; }
    public long? PartnerId { get; set; }
    public long CashAccountId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public long? SourceDocumentId { get; set; }
    public long CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? UpdatedByUserId { get; set; }
    public DateTime? PostedAtUtc { get; set; }
    public long? PostedByUserId { get; set; }
    public long? VoidedByUserId { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public DateOnly? VoidBusinessDate { get; set; }
    public string? VoidReason { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
