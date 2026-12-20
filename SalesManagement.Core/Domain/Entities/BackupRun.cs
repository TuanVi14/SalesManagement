namespace SalesManagement.Core.Domain.Entities;

public sealed class BackupRun
{
    public long Id { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public short Status { get; set; }
    public string? FileName { get; set; }
    public string? Checksum { get; set; }
    public string? ErrorCode { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    public DateTime? RestoreTestedAtUtc { get; set; }
}
