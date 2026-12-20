using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class FinanceMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureDebtItem(modelBuilder.Entity<DebtItem>());
        ConfigurePayment(modelBuilder.Entity<Payment>());
        ConfigurePaymentAllocation(modelBuilder.Entity<PaymentAllocation>());
        ConfigureDebtMovement(modelBuilder.Entity<DebtMovement>());
        ConfigureCashBalance(modelBuilder.Entity<CashBalance>());
        ConfigureCashMovement(modelBuilder.Entity<CashMovement>());
    }

    private static void ConfigureDebtItem(EntityTypeBuilder<DebtItem> builder)
    {
        builder.ToTable("DebtItems", "dbo", table =>
        {
            table.HasCheckConstraint("CK_DebtItems_Source", "(SourceDocumentId IS NOT NULL AND SourceOpeningLineId IS NULL) OR (SourceDocumentId IS NULL AND SourceOpeningLineId IS NOT NULL)");
            table.HasCheckConstraint("CK_DebtItems_Values", "Direction IN(1,2) AND OriginalAmount>=0 AND OutstandingAmount>=0 AND OutstandingAmount<=OriginalAmount");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_DebtItems");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_DebtItems_StoreId");

        builder.HasOne<Partner>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.PartnerId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtItems_Partner");
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.SourceDocumentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtItems_Document");
        builder.HasOne<OpeningLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.SourceOpeningLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtItems_Opening");

        builder.HasIndex(entity => new { entity.StoreId, entity.Direction, entity.SourceDocumentId }, "UX_DebtItems_Document")
            .IsUnique()
            .HasFilter("SourceDocumentId IS NOT NULL");

        builder.HasIndex(entity => entity.SourceOpeningLineId, "UX_DebtItems_Opening")
            .IsUnique()
            .HasFilter("SourceOpeningLineId IS NOT NULL");

        builder.HasIndex(entity => new { entity.StoreId, entity.PartnerId, entity.Direction, entity.DueDate }, "IX_DebtItems_Partner")
            .IncludeProperties(entity => new { entity.OutstandingAmount, entity.IssueDate });

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PartnerId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Direction)
            .HasColumnType("smallint");
        builder.Property(entity => entity.SourceDocumentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.SourceOpeningLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.IssueDate)
            .HasColumnType("date");
        builder.Property(entity => entity.DueDate)
            .HasColumnType("date");
        builder.Property(entity => entity.OriginalAmount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.OutstandingAmount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.LastBusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigurePayment(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", "dbo", table =>
        {
            table.HasCheckConstraint("CK_Payments_Amounts", "Amount>0 AND Status IN(0,1,2,3)");
            table.HasCheckConstraint("CK_Payments_Direction", "(Direction=1 AND Purpose IN(1,3,5,8)) OR (Direction=2 AND Purpose IN(2,4,6,7))");
            table.HasCheckConstraint("CK_Payments_Source", "(Purpose IN(5,6,7,8) AND SourceDocumentId IS NOT NULL) OR (Purpose IN(1,2,3,4) AND SourceDocumentId IS NULL)");
            table.HasCheckConstraint("CK_Payments_Partner", "Purpose NOT IN(1,2) OR PartnerId IS NOT NULL");
            table.HasCheckConstraint("CK_Payments_Posted", "Status NOT IN(1,3) OR (Number IS NOT NULL AND PostedAtUtc IS NOT NULL AND PostedByUserId IS NOT NULL)");
            table.HasCheckConstraint("CK_Payments_Void", "(Status=3 AND VoidedByUserId IS NOT NULL AND VoidedAtUtc IS NOT NULL AND VoidBusinessDate IS NOT NULL AND VoidBusinessDate>=BusinessDate AND VoidReason IS NOT NULL AND LEN(TRIM(VoidReason))>0) OR (Status<>3 AND VoidedByUserId IS NULL AND VoidedAtUtc IS NULL AND VoidBusinessDate IS NULL AND VoidReason IS NULL)");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_Payments");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_Payments_StoreId");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(entity => entity.StoreId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.CreatedByUserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UpdatedByUserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.PostedByUserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.VoidedByUserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Partner>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.PartnerId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Payments_Partner");
        builder.HasOne<CashAccount>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.CashAccountId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Payments_Account");
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.SourceDocumentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Payments_Document");

        builder.HasIndex(entity => new { entity.StoreId, entity.Direction, entity.Number }, "UX_Payments_Number")
            .IsUnique()
            .HasFilter("Number IS NOT NULL");

        builder.HasIndex(entity => new { entity.StoreId, entity.SourceDocumentId, entity.Purpose }, "UX_Payments_DocumentPurpose")
            .IsUnique()
            .HasFilter("SourceDocumentId IS NOT NULL");

        builder.HasIndex(entity => new { entity.StoreId, entity.BusinessDate, entity.Direction, entity.Status }, "IX_Payments_Period")
            .IncludeProperties(entity => new { entity.PartnerId, entity.Amount });

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Number)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Status)
            .HasColumnType("smallint")
            .HasDefaultValue(0, "DF_Payments_Status");
        builder.Property(entity => entity.Direction)
            .HasColumnType("smallint");
        builder.Property(entity => entity.Purpose)
            .HasColumnType("smallint");
        builder.Property(entity => entity.PartnerId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CashAccountId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.Amount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.Note)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.SourceDocumentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Payments_Created");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.PostedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.VoidedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.VoidedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.VoidBusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.VoidReason)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigurePaymentAllocation(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable("PaymentAllocations", "dbo", table =>
        {
            table.HasCheckConstraint("CK_PaymentAllocations_Amount", "Amount>0");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_PaymentAllocations");
        builder.HasIndex(entity => new { entity.PaymentId, entity.DebtItemId }).IsUnique().HasDatabaseName("UQ_PaymentAllocations_PaymentDebt");

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.PaymentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_PaymentAllocations_Payment");
        builder.HasOne<DebtItem>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.DebtItemId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_PaymentAllocations_DebtItem");

        builder.HasIndex(entity => entity.DebtItemId, "IX_PaymentAllocations_DebtItem")
            .IncludeProperties(entity => new { entity.Amount, entity.PaymentId });

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PaymentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.DebtItemId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Amount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
    }

    private static void ConfigureDebtMovement(EntityTypeBuilder<DebtMovement> builder)
    {
        builder.ToTable("DebtMovements", "dbo", table =>
        {
            table.HasCheckConstraint("CK_DebtMovements_Amount", "AmountDelta<>0");
            table.HasCheckConstraint("CK_DebtMovements_Source", " (MovementType=1 AND SourceOpeningLineId IS NOT NULL AND SourceDocumentId IS NULL AND SourcePaymentId IS NULL AND ReversalOfId IS NULL AND AmountDelta>0) OR (MovementType IN(2,4) AND SourceDocumentId IS NOT NULL AND SourceOpeningLineId IS NULL AND SourcePaymentId IS NULL AND ReversalOfId IS NULL AND ((MovementType=2 AND AmountDelta>0) OR (MovementType=4 AND AmountDelta<0))) OR (MovementType=3 AND SourcePaymentId IS NOT NULL AND SourceDocumentId IS NULL AND SourceOpeningLineId IS NULL AND ReversalOfId IS NULL AND AmountDelta<0) OR (MovementType=5 AND ReversalOfId IS NOT NULL AND SourceDocumentId IS NULL AND SourcePaymentId IS NULL AND SourceOpeningLineId IS NULL) ");
            table.HasCheckConstraint("CK_DebtMovements_NotSelf", "ReversalOfId IS NULL OR ReversalOfId<>Id");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_DebtMovements");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_DebtMovements_StoreId");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<DebtMovement>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ReversalOfId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtMovements_Reversal");
        builder.HasOne<DebtItem>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.DebtItemId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtMovements_Item");
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.SourceDocumentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtMovements_Document");
        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.SourcePaymentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtMovements_Payment");
        builder.HasOne<OpeningLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.SourceOpeningLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DebtMovements_Opening");

        builder.HasIndex(entity => new { entity.DebtItemId, entity.SourceDocumentId, entity.MovementType }, "UX_DebtMovements_Document")
            .IsUnique()
            .HasFilter("SourceDocumentId IS NOT NULL");

        builder.HasIndex(entity => new { entity.DebtItemId, entity.SourcePaymentId, entity.MovementType }, "UX_DebtMovements_Payment")
            .IsUnique()
            .HasFilter("SourcePaymentId IS NOT NULL");

        builder.HasIndex(entity => entity.SourceOpeningLineId, "UX_DebtMovements_Opening")
            .IsUnique()
            .HasFilter("SourceOpeningLineId IS NOT NULL");

        builder.HasIndex(entity => entity.ReversalOfId, "UX_DebtMovements_Reversal")
            .IsUnique()
            .HasFilter("ReversalOfId IS NOT NULL");

        builder.HasIndex(entity => new { entity.DebtItemId, entity.BusinessDate, entity.Id }, "IX_DebtMovements_Period")
            .IncludeProperties(entity => entity.AmountDelta);

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.DebtItemId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_DebtMovements_Posted");
        builder.Property(entity => entity.AmountDelta)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.SourceDocumentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.SourcePaymentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.SourceOpeningLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.MovementType)
            .HasColumnType("smallint");
        builder.Property(entity => entity.ReversalOfId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
    }

    private static void ConfigureCashBalance(EntityTypeBuilder<CashBalance> builder)
    {
        builder.ToTable("CashBalances", "dbo", table =>
        {
            table.HasCheckConstraint("CK_CashBalances_NonNegative", "BalanceVnd>=0");
        });

        builder.HasKey(entity => entity.CashAccountId).HasName("PK_CashBalances");

        builder.HasOne<CashAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CashAccountId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(entity => entity.CashAccountId)
            .HasColumnType("bigint")
            .ValueGeneratedNever();
        builder.Property(entity => entity.BalanceVnd)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_CashBalances_Balance");
        builder.Property(entity => entity.LastBusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureCashMovement(EntityTypeBuilder<CashMovement> builder)
    {
        builder.ToTable("CashMovements", "dbo", table =>
        {
            table.HasCheckConstraint("CK_CashMovements_Amount", "AmountDelta<>0");
            table.HasCheckConstraint("CK_CashMovements_Source", " (PaymentId IS NOT NULL AND OpeningLineId IS NULL AND ReversalOfId IS NULL) OR (PaymentId IS NULL AND OpeningLineId IS NOT NULL AND ReversalOfId IS NULL AND AmountDelta>0) OR (PaymentId IS NULL AND OpeningLineId IS NULL AND ReversalOfId IS NOT NULL) ");
            table.HasCheckConstraint("CK_CashMovements_NotSelf", "ReversalOfId IS NULL OR ReversalOfId<>Id");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_CashMovements");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_CashMovements_StoreId");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<CashMovement>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ReversalOfId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_CashMovements_Reversal");
        builder.HasOne<CashAccount>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.CashAccountId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_CashMovements_Account");
        builder.HasOne<CashBalance>()
            .WithMany()
            .HasForeignKey(entity => entity.CashAccountId)
            .HasPrincipalKey(entity => entity.CashAccountId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_CashMovements_Balance");
        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.PaymentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_CashMovements_Payment");
        builder.HasOne<OpeningLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.OpeningLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_CashMovements_Opening");

        builder.HasIndex(entity => entity.PaymentId, "UX_CashMovements_Payment")
            .IsUnique()
            .HasFilter("PaymentId IS NOT NULL");

        builder.HasIndex(entity => entity.OpeningLineId, "UX_CashMovements_Opening")
            .IsUnique()
            .HasFilter("OpeningLineId IS NOT NULL");

        builder.HasIndex(entity => entity.ReversalOfId, "UX_CashMovements_Reversal")
            .IsUnique()
            .HasFilter("ReversalOfId IS NOT NULL");

        builder.HasIndex(entity => new { entity.CashAccountId, entity.BusinessDate, entity.Id }, "IX_CashMovements_Period")
            .IncludeProperties(entity => entity.AmountDelta);

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CashAccountId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_CashMovements_Posted");
        builder.Property(entity => entity.AmountDelta)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.PaymentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.OpeningLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ReversalOfId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
    }
}
