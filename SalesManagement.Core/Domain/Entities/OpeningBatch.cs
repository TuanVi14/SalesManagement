namespace SalesManagement.Core.Domain.Entities;

public sealed class OpeningBatch
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public string? Number { get; set; }
    public DateOnly BusinessDate { get; set; }
    public short Status { get; set; }
    public string? SourceFileHash { get; set; }
    public string? Note { get; set; }
    public long CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public long? PostedByUserId { get; set; }
    public DateTime? PostedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
