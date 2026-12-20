namespace SalesManagement.Core.Domain.ReadModels;

public sealed class DebtReconciliation
{
    public long DebtItemId { get; init; }
    public long StoreId { get; init; }
    public long PartnerId { get; init; }
    public short Direction { get; init; }
    public decimal OutstandingAmount { get; init; }
    public decimal LedgerAmount { get; init; }
    public decimal Difference { get; init; }
}
