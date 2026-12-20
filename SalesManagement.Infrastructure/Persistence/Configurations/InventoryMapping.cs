using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class InventoryMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureInventoryCount(modelBuilder.Entity<InventoryCount>());
        ConfigureInventoryCountLine(modelBuilder.Entity<InventoryCountLine>());
        ConfigureOpeningBatch(modelBuilder.Entity<OpeningBatch>());
        ConfigureOpeningLine(modelBuilder.Entity<OpeningLine>());
        ConfigureStockBalance(modelBuilder.Entity<StockBalance>());
        ConfigureStockMovement(modelBuilder.Entity<StockMovement>());
    }

    private static void ConfigureInventoryCount(EntityTypeBuilder<InventoryCount> builder)
    {
        builder.ToTable("InventoryCounts", "dbo", table =>
        {
            table.HasCheckConstraint("CK_InventoryCounts_Status", "Status IN(0,1,2)");
            table.HasCheckConstraint("CK_InventoryCounts_Posted", "Status<>1 OR (Number IS NOT NULL AND ApprovedBy IS NOT NULL AND PostedAtUtc IS NOT NULL)");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_InventoryCounts");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_InventoryCounts_StoreId");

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
            .HasForeignKey(entity => entity.ApprovedBy)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.WarehouseId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_InventoryCounts_Warehouse");

        builder.HasIndex(entity => new { entity.StoreId, entity.Number }, "UX_InventoryCounts_Number")
            .IsUnique()
            .HasFilter("Number IS NOT NULL");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.WarehouseId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Number)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.Status)
            .HasColumnType("smallint")
            .HasDefaultValue(0, "DF_InventoryCounts_Status");
        builder.Property(entity => entity.Note)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_InventoryCounts_Created");
        builder.Property(entity => entity.ApprovedBy)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureInventoryCountLine(EntityTypeBuilder<InventoryCountLine> builder)
    {
        builder.ToTable("InventoryCountLines", "dbo", table =>
        {
            table.HasCheckConstraint("CK_InventoryCountLines_Values", "ExpectedQuantityBase>=0 AND CountedQuantityBase>=0 AND (AdjustmentCost IS NULL OR AdjustmentCost>=0) AND (DeltaQuantity IS NULL OR DeltaQuantity=CountedQuantityBase-ExpectedQuantityBase) AND LEN(TRIM(Reason))>0");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_InventoryCountLines");
        builder.HasIndex(entity => new { entity.CountId, entity.ProductId }).IsUnique().HasDatabaseName("UQ_InventoryCountLines_CountProduct");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_InventoryCountLines_StoreId");

        builder.HasOne<InventoryCount>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.CountId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_InventoryCountLines_Count");
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ProductId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_InventoryCountLines_Product");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CountId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ProductId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ExpectedQuantityBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.ExpectedVersion)
            .HasColumnType("binary(8)")
            .HasMaxLength(8)
            .IsFixedLength();
        builder.Property(entity => entity.CountedQuantityBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.AdjustmentCost)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.Reason)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.DeltaQuantity)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
    }

    private static void ConfigureOpeningBatch(EntityTypeBuilder<OpeningBatch> builder)
    {
        builder.ToTable("OpeningBatches", "dbo", table =>
        {
            table.HasCheckConstraint("CK_OpeningBatches_Status", "Status IN(0,1,2)");
            table.HasCheckConstraint("CK_OpeningBatches_Posted", "Status<>1 OR (Number IS NOT NULL AND PostedByUserId IS NOT NULL AND PostedAtUtc IS NOT NULL)");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_OpeningBatches");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_OpeningBatches_StoreId");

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
            .HasForeignKey(entity => entity.PostedByUserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(entity => new { entity.StoreId, entity.Number }, "UX_OpeningBatches_Number")
            .IsUnique()
            .HasFilter("Number IS NOT NULL");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Number)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.Status)
            .HasColumnType("smallint")
            .HasDefaultValue(0, "DF_OpeningBatches_Status");
        builder.Property(entity => entity.SourceFileHash)
            .HasColumnType("varchar(128)")
            .HasMaxLength(128)
            .IsUnicode(false);
        builder.Property(entity => entity.Note)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_OpeningBatches_Created");
        builder.Property(entity => entity.PostedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureOpeningLine(EntityTypeBuilder<OpeningLine> builder)
    {
        builder.ToTable("OpeningLines", "dbo", table =>
        {
            table.HasCheckConstraint("CK_OpeningLines_Value", "ValueVnd>=0");
            table.HasCheckConstraint("CK_OpeningLines_Kind", " (Kind=1 AND ProductId IS NOT NULL AND WarehouseId IS NOT NULL AND PartnerId IS NULL AND CashAccountId IS NULL AND QuantityBase IS NOT NULL AND QuantityBase>=0 AND (QuantityBase>0 OR ValueVnd=0) AND DueDate IS NULL) OR (Kind IN(2,3) AND ProductId IS NULL AND WarehouseId IS NULL AND PartnerId IS NOT NULL AND CashAccountId IS NULL AND QuantityBase IS NULL) OR (Kind=4 AND ProductId IS NULL AND WarehouseId IS NULL AND PartnerId IS NULL AND CashAccountId IS NOT NULL AND QuantityBase IS NULL AND DueDate IS NULL) ");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_OpeningLines");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_OpeningLines_StoreId");

        builder.HasOne<OpeningBatch>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.BatchId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OpeningLines_Batch");
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ProductId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OpeningLines_Product");
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.WarehouseId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OpeningLines_Warehouse");
        builder.HasOne<Partner>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.PartnerId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OpeningLines_Partner");
        builder.HasOne<CashAccount>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.CashAccountId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OpeningLines_Account");

        builder.HasIndex(entity => new { entity.BatchId, entity.Kind, entity.SourceRef }, "UX_OpeningLines_SourceRef")
            .IsUnique()
            .HasFilter("SourceRef IS NOT NULL");

        builder.HasIndex(entity => new { entity.BatchId, entity.WarehouseId, entity.ProductId }, "UX_OpeningLines_Stock")
            .IsUnique()
            .HasFilter("Kind=1");

        builder.HasIndex(entity => new { entity.BatchId, entity.CashAccountId }, "UX_OpeningLines_Cash")
            .IsUnique()
            .HasFilter("Kind=4");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.BatchId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Kind)
            .HasColumnType("smallint");
        builder.Property(entity => entity.ProductId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.WarehouseId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PartnerId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CashAccountId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.QuantityBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.ValueVnd)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.DueDate)
            .HasColumnType("date");
        builder.Property(entity => entity.SourceRef)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
    }

    private static void ConfigureStockBalance(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable("StockBalances", "dbo", table =>
        {
            table.HasCheckConstraint("CK_StockBalances_Values", "QuantityBase>=0 AND ValueVnd>=0 AND (QuantityBase>0 OR ValueVnd=0)");
        });

        builder.HasKey(entity => new { entity.StoreId, entity.WarehouseId, entity.ProductId }).HasName("PK_StockBalances");

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.WarehouseId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockBalances_Warehouse");
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ProductId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockBalances_Product");

        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.WarehouseId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ProductId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.QuantityBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6)
            .HasDefaultValue(0m, "DF_StockBalances_Qty");
        builder.Property(entity => entity.ValueVnd)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_StockBalances_Value");
        builder.Property(entity => entity.LastBusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureStockMovement(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("StockMovements", "dbo", table =>
        {
            table.HasCheckConstraint("CK_StockMovements_Values", "QuantityDelta<>0 AND (CostUnitSnapshot IS NULL OR CostUnitSnapshot>=0) AND ((QuantityDelta>0 AND ValueDelta>=0) OR (QuantityDelta<0 AND ValueDelta<=0))");
            table.HasCheckConstraint("CK_StockMovements_Source", " (MovementType=1 AND OpeningLineId IS NOT NULL AND DocumentLineId IS NULL AND CountLineId IS NULL AND ReversalOfId IS NULL AND QuantityDelta>0) OR (MovementType IN(2,3,4,5) AND DocumentLineId IS NOT NULL AND CountLineId IS NULL AND OpeningLineId IS NULL AND ReversalOfId IS NULL AND ((MovementType IN(2,4) AND QuantityDelta>0) OR (MovementType IN(3,5) AND QuantityDelta<0))) OR (MovementType=6 AND CountLineId IS NOT NULL AND DocumentLineId IS NULL AND OpeningLineId IS NULL AND ReversalOfId IS NULL) OR (MovementType=7 AND ReversalOfId IS NOT NULL AND DocumentLineId IS NULL AND CountLineId IS NULL AND OpeningLineId IS NULL) ");
            table.HasCheckConstraint("CK_StockMovements_NotSelf", "ReversalOfId IS NULL OR ReversalOfId<>Id");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_StockMovements");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_StockMovements_StoreId");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<StockMovement>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ReversalOfId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockMovements_Reversal");
        builder.HasOne<StockBalance>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.WarehouseId, entity.ProductId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.WarehouseId, entity.ProductId })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockMovements_Balance");
        builder.HasOne<DocumentLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.DocumentLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockMovements_DocumentLine");
        builder.HasOne<InventoryCountLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.CountLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockMovements_CountLine");
        builder.HasOne<OpeningLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.OpeningLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_StockMovements_OpeningLine");

        builder.HasIndex(entity => entity.DocumentLineId, "UX_StockMovements_DocLine")
            .IsUnique()
            .HasFilter("DocumentLineId IS NOT NULL");

        builder.HasIndex(entity => entity.CountLineId, "UX_StockMovements_CountLine")
            .IsUnique()
            .HasFilter("CountLineId IS NOT NULL");

        builder.HasIndex(entity => entity.OpeningLineId, "UX_StockMovements_OpeningLine")
            .IsUnique()
            .HasFilter("OpeningLineId IS NOT NULL");

        builder.HasIndex(entity => entity.ReversalOfId, "UX_StockMovements_Reversal")
            .IsUnique()
            .HasFilter("ReversalOfId IS NOT NULL");

        builder.HasIndex(entity => new { entity.StoreId, entity.WarehouseId, entity.ProductId, entity.BusinessDate, entity.Id }, "IX_StockMovements_Period")
            .IncludeProperties(entity => new { entity.QuantityDelta, entity.ValueDelta });

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.WarehouseId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ProductId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_StockMovements_Posted");
        builder.Property(entity => entity.DocumentLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CountLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.OpeningLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.MovementType)
            .HasColumnType("smallint");
        builder.Property(entity => entity.QuantityDelta)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.ValueDelta)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.CostUnitSnapshot)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.ReversalOfId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
    }
}
