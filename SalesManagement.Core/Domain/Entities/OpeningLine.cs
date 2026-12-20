namespace SalesManagement.Core.Domain.Entities;

public sealed class OpeningLine
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long BatchId { get; set; }
    public short Kind { get; set; }
    public long? ProductId { get; set; }
    public long? WarehouseId { get; set; }
    public long? PartnerId { get; set; }
    public long? CashAccountId { get; set; }
    public decimal? QuantityBase { get; set; }
    public decimal ValueVnd { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? SourceRef { get; set; }
}
