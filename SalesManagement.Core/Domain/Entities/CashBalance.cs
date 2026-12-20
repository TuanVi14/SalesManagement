namespace SalesManagement.Core.Domain.Entities;

public sealed class CashBalance
{
    public long CashAccountId { get; set; }
    public decimal BalanceVnd { get; set; }
    public DateOnly? LastBusinessDate { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}
