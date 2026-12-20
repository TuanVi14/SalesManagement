namespace SalesManagement.Core.Domain.Entities;

public sealed class IdempotencyRequest
{
    public long StoreId { get; set; }
    public long UserId { get; set; }
    public string Operation { get; set; } = null!;
    public Guid Key { get; set; }
    public string RequestHash { get; set; } = null!;
    public int StatusCode { get; set; }
    public string? ResultRef { get; set; }
    public string? ResultJson { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
