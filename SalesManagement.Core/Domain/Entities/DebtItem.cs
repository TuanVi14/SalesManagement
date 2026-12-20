namespace SalesManagement.Core.Domain.Entities;

public sealed class DebtItem
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long PartnerId { get; set; }
    public short Direction { get; set; }
    public long? SourceDocumentId { get; set; }
    public long? SourceOpeningLineId { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal OriginalAmount { get; set; }
    public decimal OutstandingAmount { get; set; }
    public DateOnly? LastBusinessDate { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
