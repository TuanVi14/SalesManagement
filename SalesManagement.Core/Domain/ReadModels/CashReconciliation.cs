namespace SalesManagement.Core.Domain.ReadModels;

public sealed class CashReconciliation
{
    public long CashAccountId { get; init; }
    public decimal BalanceVnd { get; init; }
    public decimal LedgerAmount { get; init; }
    public decimal Difference { get; init; }
}
