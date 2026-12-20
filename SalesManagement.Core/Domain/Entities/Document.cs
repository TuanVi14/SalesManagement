namespace SalesManagement.Core.Domain.Entities;

public sealed class Document
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public short DocType { get; set; }
    public string? Number { get; set; }
    public short Status { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime? PostedAtUtc { get; set; }
    public long? PartnerId { get; set; }
    public string? PartnerNameSnapshot { get; set; }
    public string? PartnerAddressSnapshot { get; set; }
    public long? OriginalDocumentId { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal Total { get; set; }
    public decimal PaidAtPosting { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? Note { get; set; }
    public long CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? UpdatedByUserId { get; set; }
    public long? PostedBy { get; set; }
    public long? VoidedBy { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public DateOnly? VoidBusinessDate { get; set; }
    public string? VoidReason { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
