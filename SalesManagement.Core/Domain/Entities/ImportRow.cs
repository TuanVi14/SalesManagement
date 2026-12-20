namespace SalesManagement.Core.Domain.Entities;

public sealed class ImportRow
{
    public long Id { get; set; }
    public long BatchId { get; set; }
    public int RowNo { get; set; }
    public string Payload { get; set; } = null!;
    public string? ErrorCode { get; set; }
    public string? NormalizedKey { get; set; }
}
