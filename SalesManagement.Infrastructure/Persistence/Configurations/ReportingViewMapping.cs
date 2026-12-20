using Microsoft.EntityFrameworkCore;
using SalesManagement.Core.Domain.ReadModels;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class ReportingViewMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var stockReconciliation = modelBuilder.Entity<StockReconciliation>();
        stockReconciliation.HasNoKey().ToView("vw_StockReconciliation", "dbo");
        stockReconciliation.Property(entity => entity.QuantityBase).HasPrecision(19, 6);
        stockReconciliation.Property(entity => entity.ValueVnd).HasPrecision(19, 0);
        stockReconciliation.Property(entity => entity.LedgerQuantity).HasPrecision(19, 6);
        stockReconciliation.Property(entity => entity.LedgerValue).HasPrecision(38, 0);
        stockReconciliation.Property(entity => entity.QuantityDifference).HasPrecision(20, 6);
        stockReconciliation.Property(entity => entity.ValueDifference).HasPrecision(38, 0);

        var debtReconciliation = modelBuilder.Entity<DebtReconciliation>();
        debtReconciliation.HasNoKey().ToView("vw_DebtReconciliation", "dbo");
        debtReconciliation.Property(entity => entity.OutstandingAmount).HasPrecision(19, 0);
        debtReconciliation.Property(entity => entity.LedgerAmount).HasPrecision(38, 0);
        debtReconciliation.Property(entity => entity.Difference).HasPrecision(38, 0);

        var cashReconciliation = modelBuilder.Entity<CashReconciliation>();
        cashReconciliation.HasNoKey().ToView("vw_CashReconciliation", "dbo");
        cashReconciliation.Property(entity => entity.BalanceVnd).HasPrecision(19, 0);
        cashReconciliation.Property(entity => entity.LedgerAmount).HasPrecision(38, 0);
        cashReconciliation.Property(entity => entity.Difference).HasPrecision(38, 0);

        var documentReconciliation = modelBuilder.Entity<DocumentReconciliation>();
        documentReconciliation.HasNoKey().ToView("vw_DocumentReconciliation", "dbo");
        documentReconciliation.Property(entity => entity.Number).HasMaxLength(50);
        documentReconciliation.Property(entity => entity.Subtotal).HasPrecision(19, 0);
        documentReconciliation.Property(entity => entity.DiscountAmount).HasPrecision(19, 0);
        documentReconciliation.Property(entity => entity.Total).HasPrecision(19, 0);
        documentReconciliation.Property(entity => entity.LineGross).HasPrecision(38, 0);
        documentReconciliation.Property(entity => entity.LineDiscount).HasPrecision(38, 0);
        documentReconciliation.Property(entity => entity.LineNet).HasPrecision(38, 0);
        documentReconciliation.Property(entity => entity.TotalDifference).HasPrecision(38, 0);

        var salesProfitMovement = modelBuilder.Entity<SalesProfitMovement>();
        salesProfitMovement.HasNoKey().ToView("vw_SalesProfitMovements", "dbo");
        salesProfitMovement.Property(entity => entity.NetRevenue).HasPrecision(19, 0);
        salesProfitMovement.Property(entity => entity.CostOfGoodsSold).HasPrecision(19, 0);
    }
}
