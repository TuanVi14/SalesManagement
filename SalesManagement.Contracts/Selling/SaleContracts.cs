namespace SalesManagement.Contracts.Selling;

public sealed record SaleLineRequest(
    long ProductId, long WarehouseId, long UnitId, decimal Quantity, decimal UnitPrice, bool IsPromotion = false);

public sealed record SaleDraftRequest(
    long? PartnerId, DateOnly BusinessDate, DateOnly? DueDate, string? Note,
    decimal? DiscountAmount, decimal? DiscountPercent, decimal PaidAmount, long? CashAccountId,
    IReadOnlyList<SaleLineRequest> Lines, byte[]? ExpectedVersion = null, string? DocType = null);

public sealed record PostSaleRequest(byte[] ExpectedVersion);

public sealed record SaleLineResponse(
    long Id, int LineNo, long ProductId, string ProductCode, string ProductName, long WarehouseId,
    long UnitId, string UnitName, decimal Quantity, decimal FactorToBase, decimal QuantityBase,
    decimal UnitPrice, bool IsPromotion, decimal GrossAmount, decimal AllocatedDiscount, decimal NetAmount,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] decimal? CostAmount = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] decimal? CostUnitSnapshot = null);

public sealed record SaleDocumentResponse(
    long Id, string? Number, short Status, DateOnly BusinessDate, long? PartnerId, string? PartnerName,
    DateOnly? DueDate, string? Note, decimal Subtotal, decimal DiscountAmount, decimal Total,
    decimal PaidAmount, decimal OutstandingAmount, long? CashAccountId, string? PaymentNumber,
    byte[] RowVersion, DateTime CreatedAtUtc, DateTime? PostedAtUtc, IReadOnlyList<SaleLineResponse> Lines, string? PartnerAddress = null);
