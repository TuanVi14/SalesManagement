namespace SalesManagement.Contracts.Purchasing;

public sealed record PurchaseLineRequest(
    long ProductId, long WarehouseId, long UnitId, decimal Quantity, decimal UnitPrice, bool IsPromotion = false);

public sealed record PurchaseDraftRequest(
    long PartnerId, DateOnly BusinessDate, DateOnly? DueDate, string? Note,
    decimal? DiscountAmount, decimal? DiscountPercent, decimal PaidAmount, long? CashAccountId,
    IReadOnlyList<PurchaseLineRequest> Lines, byte[]? ExpectedVersion = null, string? DocType = null);

public sealed record PostPurchaseRequest(byte[] ExpectedVersion);

public sealed record PurchaseLineResponse(
    long Id, int LineNo, long ProductId, string ProductCode, string ProductName, long WarehouseId,
    long UnitId, string UnitName, decimal Quantity, decimal FactorToBase, decimal QuantityBase,
    decimal UnitPrice, bool IsPromotion, decimal GrossAmount, decimal AllocatedDiscount, decimal NetAmount);

public sealed record PurchaseDocumentResponse(
    long Id, string? Number, short Status, DateOnly BusinessDate, long PartnerId, string? PartnerName,
    DateOnly? DueDate, string? Note, decimal Subtotal, decimal DiscountAmount, decimal Total,
    decimal PaidAmount, decimal OutstandingAmount, long? CashAccountId, string? PaymentNumber,
    byte[] RowVersion, DateTime CreatedAtUtc, DateTime? PostedAtUtc, IReadOnlyList<PurchaseLineResponse> Lines);
