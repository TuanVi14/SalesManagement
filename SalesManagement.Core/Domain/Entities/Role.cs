namespace SalesManagement.Core.Domain.Entities;

public sealed class Role
{
    public long Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
}
