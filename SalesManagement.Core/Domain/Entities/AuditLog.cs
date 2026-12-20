namespace SalesManagement.Core.Domain.Entities;

public sealed class AuditLog
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long? UserId { get; set; }
    public string Action { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public long? EntityId { get; set; }
    public Guid CorrelationId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string? Reason { get; set; }
    public string? ChangeSummary { get; set; }
}
