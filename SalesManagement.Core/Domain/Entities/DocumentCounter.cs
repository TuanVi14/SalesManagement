namespace SalesManagement.Core.Domain.Entities;

public sealed class DocumentCounter
{
    public long StoreId { get; set; }
    public short DocType { get; set; }
    public short BusinessYear { get; set; }
    public long NextNumber { get; set; } = 1L;
}
