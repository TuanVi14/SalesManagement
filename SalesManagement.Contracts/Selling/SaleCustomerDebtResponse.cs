namespace SalesManagement.Contracts.Selling;

public sealed record SaleCustomerDebtResponse(long PartnerId, decimal OutstandingAmount, DateTimeOffset AsOfUtc);
