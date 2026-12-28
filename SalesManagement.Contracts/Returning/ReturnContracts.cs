using System.Text.Json.Serialization;

namespace SalesManagement.Contracts.Returning;

public sealed record ReturnLineRequest(long OriginalLineId, decimal Quantity);

public sealed record ReturnDraftRequest(long OriginalDocumentId, DateOnly BusinessDate,
    string? Note, IReadOnlyList<ReturnLineRequest> Lines, byte[]? ExpectedVersion = null);

public sealed record PostReturnRequest(byte[] ExpectedVersion, long? CashAccountId = null, decimal? ConfirmedRefundAmount = null);

public sealed record ReturnOriginSummary(long Id, string? Number, DateOnly BusinessDate, string? PartnerName, decimal Total);

public sealed record ReturnOriginLine(long Id, int LineNo, long ProductId, string ProductCode, string ProductName,
    long UnitId, string UnitName, long WarehouseId, decimal QuantityEntered, decimal Factor, decimal QuantityBase,
    decimal RemainingBase, decimal NetAmount, bool IsPromotion);

public sealed record ReturnOriginResponse(ReturnOriginSummary Document, decimal OutstandingAmount,
    IReadOnlyList<ReturnOriginLine> Lines);

public sealed record ReturnSummary(long Id, string? Number, short Status, DateOnly BusinessDate, long OriginalDocumentId,
    string? PartnerName, decimal Total);

public sealed record ReturnPreviewResponse(decimal Total, decimal Subtotal, decimal DiscountAmount,
    decimal OriginalOutstandingAmount, decimal DebtReduction, decimal RefundAmount, IReadOnlyList<ReturnLineResponse> Lines);

public sealed record ReturnLineResponse(long Id, int LineNo, long OriginalLineId, long ProductId, string ProductCode,
    string ProductName, long UnitId, string UnitName, long WarehouseId, decimal QuantityEntered, decimal Factor,
    decimal QuantityBase, decimal UnitPrice, bool IsPromotion, decimal GrossAmount, decimal AllocatedDiscount, decimal NetAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostUnitSnapshot);

public sealed record ReturnDocumentResponse(long Id, string? Number, short Status, DateOnly BusinessDate, long OriginalDocumentId,
    long? PartnerId, string? PartnerName, string? Note, decimal Subtotal, decimal DiscountAmount, decimal Total, decimal DebtReduction,
    decimal RefundAmount, long? CashAccountId, string? PaymentNumber, byte[] RowVersion, IReadOnlyList<ReturnLineResponse> Lines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PurchaseCostVariance);
