namespace SalesManagement.Core.Domain.Entities;

public sealed class AuthSession
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string RefreshTokenHash { get; set; } = null!;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public int SecurityVersion { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
