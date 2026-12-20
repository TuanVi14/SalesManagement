namespace SalesManagement.Core.Domain.Entities;

public sealed class DocumentLine
{
    public long Id { get; set; }
    public long StoreId { get; set; }
    public long DocumentId { get; set; }
    public int LineNo { get; set; }
    public long ProductId { get; set; }
    public long WarehouseId { get; set; }
    public long UnitId { get; set; }
    public string ProductNameSnapshot { get; set; } = null!;
    public string ProductCodeSnapshot { get; set; } = null!;
    public string UnitNameSnapshot { get; set; } = null!;
    public decimal QuantityEntered { get; set; }
    public decimal FactorSnapshot { get; set; }
    public decimal QuantityBase { get; set; }
    public decimal UnitPrice { get; set; }
    public bool IsPromotion { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal AllocatedDiscount { get; set; }
    public decimal NetAmount { get; set; }
    public long? OriginalLineId { get; set; }
    public decimal? CostAmount { get; set; }
    public decimal? CostUnitSnapshot { get; set; }
}
