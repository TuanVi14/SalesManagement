namespace SalesManagement.Contracts.Selling;

public sealed record StockAvailabilityResponse(long WarehouseId, long ProductId, decimal QuantityBase, DateTimeOffset AsOfUtc);
