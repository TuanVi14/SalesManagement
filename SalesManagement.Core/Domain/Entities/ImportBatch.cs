namespace SalesManagement.Core.Domain.Entities;

public sealed class ImportBatch
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public string SourceHash { get; set; } = null!;
    public short Kind { get; set; }
    public short Status { get; set; }
    public long CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CommittedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
