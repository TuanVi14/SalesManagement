using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class CatalogMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureStore(modelBuilder.Entity<Store>());
        ConfigureWarehouse(modelBuilder.Entity<Warehouse>());
        ConfigureProductGroup(modelBuilder.Entity<ProductGroup>());
        ConfigureUnit(modelBuilder.Entity<Unit>());
        ConfigureProduct(modelBuilder.Entity<Product>());
        ConfigureProductUnit(modelBuilder.Entity<ProductUnit>());
        ConfigurePartnerGroup(modelBuilder.Entity<PartnerGroup>());
        ConfigurePartner(modelBuilder.Entity<Partner>());
        ConfigureCashAccount(modelBuilder.Entity<CashAccount>());
    }

    private static void ConfigureStore(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("Stores", "dbo", table =>
        {
            table.HasCheckConstraint("CK_Stores_Currency", "Currency = 'VND'");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_Stores");

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(entity => new { entity.Id, entity.DefaultWarehouseId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Stores_DefaultWarehouse");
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

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.Address)
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500);
        builder.Property(entity => entity.Phone)
            .HasColumnType("nvarchar(30)")
            .HasMaxLength(30);
        builder.Property(entity => entity.Currency)
            .HasColumnType("char(3)")
            .HasMaxLength(3)
            .IsUnicode(false)
            .IsFixedLength()
            .HasDefaultValue("VND", "DF_Stores_Currency");
        builder.Property(entity => entity.TimeZone)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .HasDefaultValue("SE Asia Standard Time", "DF_Stores_TimeZone");
        builder.Property(entity => entity.DefaultWarehouseId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Stores_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureWarehouse(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("Warehouses", "dbo");

        builder.HasKey(entity => entity.Id).HasName("PK_Warehouses");
        builder.HasIndex(entity => new { entity.StoreId, entity.Code }).IsUnique().HasDatabaseName("UQ_Warehouses_StoreCode");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_Warehouses_StoreId");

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

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_Warehouses_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Warehouses_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureProductGroup(EntityTypeBuilder<ProductGroup> builder)
    {
        builder.ToTable("ProductGroups", "dbo", table =>
        {
            table.HasCheckConstraint("CK_ProductGroups_NotSelf", "ParentId IS NULL OR ParentId <> Id");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_ProductGroups");
        builder.HasIndex(entity => new { entity.StoreId, entity.Code }).IsUnique().HasDatabaseName("UQ_ProductGroups_StoreCode");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_ProductGroups_StoreId");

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
        builder.HasOne<ProductGroup>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ParentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_ProductGroups_Parent");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.ParentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_ProductGroups_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_ProductGroups_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureUnit(EntityTypeBuilder<Unit> builder)
    {
        builder.ToTable("Units", "dbo");

        builder.HasKey(entity => entity.Id).HasName("PK_Units");
        builder.HasIndex(entity => entity.Code).IsUnique().HasDatabaseName("UQ_Units_Code");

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

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_Units_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Units_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureProduct(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products", "dbo", table =>
        {
            table.HasCheckConstraint("CK_Products_Prices", "DefaultSalePrice>=0 AND (LastPurchasePrice IS NULL OR LastPurchasePrice>=0) AND MinStockBase>=0");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_Products");
        builder.HasIndex(entity => new { entity.StoreId, entity.Code }).IsUnique().HasDatabaseName("UQ_Products_StoreCode");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_Products_StoreId");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(entity => entity.StoreId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(entity => entity.BaseUnitId)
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
        builder.HasOne<ProductGroup>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.GroupId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Products_Group");

        builder.HasIndex(entity => new { entity.StoreId, entity.Name }, "IX_Products_Name")
            .IncludeProperties(entity => new { entity.Code, entity.IsActive, entity.DefaultSalePrice });

        builder.HasIndex(entity => new { entity.StoreId, entity.GroupId }, "IX_Products_Group");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.GroupId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Type)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.BaseUnitId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.DefaultSalePrice)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6)
            .HasDefaultValue(0m, "DF_Products_Price");
        builder.Property(entity => entity.LastPurchasePrice)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.MinStockBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6)
            .HasDefaultValue(0m, "DF_Products_MinStock");
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_Products_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Products_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureProductUnit(EntityTypeBuilder<ProductUnit> builder)
    {
        builder.ToTable("ProductUnits", "dbo", table =>
        {
            table.HasCheckConstraint("CK_ProductUnits_Factor", "FactorToBase>0");
            table.HasCheckConstraint("CK_ProductUnits_Barcode", "Barcode IS NULL OR LEN(TRIM(Barcode))>0");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_ProductUnits");
        builder.HasIndex(entity => new { entity.ProductId, entity.UnitId }).IsUnique().HasDatabaseName("UQ_ProductUnits_ProductUnit");

        builder.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(entity => entity.UnitId)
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
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ProductId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_ProductUnits_Product");

        builder.HasIndex(entity => new { entity.StoreId, entity.Barcode }, "UX_ProductUnits_StoreBarcode")
            .IsUnique()
            .HasFilter("Barcode IS NOT NULL");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ProductId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UnitId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.FactorToBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.Barcode)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_ProductUnits_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_ProductUnits_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigurePartnerGroup(EntityTypeBuilder<PartnerGroup> builder)
    {
        builder.ToTable("PartnerGroups", "dbo");

        builder.HasKey(entity => entity.Id).HasName("PK_PartnerGroups");
        builder.HasIndex(entity => new { entity.StoreId, entity.Code }).IsUnique().HasDatabaseName("UQ_PartnerGroups_StoreCode");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_PartnerGroups_StoreId");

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

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_PartnerGroups_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_PartnerGroups_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigurePartner(EntityTypeBuilder<Partner> builder)
    {
        builder.ToTable("Partners", "dbo", table =>
        {
            table.HasCheckConstraint("CK_Partners_Role", "IsCustomer=1 OR IsSupplier=1");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_Partners");
        builder.HasIndex(entity => new { entity.StoreId, entity.Code }).IsUnique().HasDatabaseName("UQ_Partners_StoreCode");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_Partners_StoreId");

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
        builder.HasOne<PartnerGroup>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.GroupId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Partners_Group");

        builder.HasIndex(entity => new { entity.StoreId, entity.FullName }, "IX_Partners_Name")
            .IncludeProperties(entity => new { entity.Code, entity.Phone, entity.IsActive });

        builder.HasIndex(entity => new { entity.StoreId, entity.Phone }, "IX_Partners_Phone");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.FullName)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.ShortName)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.Phone)
            .HasColumnType("nvarchar(30)")
            .HasMaxLength(30);
        builder.Property(entity => entity.Address)
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500);
        builder.Property(entity => entity.Region)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.GroupId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.IsCustomer)
            .HasColumnType("bit");
        builder.Property(entity => entity.IsSupplier)
            .HasColumnType("bit");
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_Partners_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Partners_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureCashAccount(EntityTypeBuilder<CashAccount> builder)
    {
        builder.ToTable("CashAccounts", "dbo", table =>
        {
            table.HasCheckConstraint("CK_CashAccounts_Method", "Method IN (1,2)");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_CashAccounts");
        builder.HasIndex(entity => new { entity.StoreId, entity.Code }).IsUnique().HasDatabaseName("UQ_CashAccounts_StoreCode");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_CashAccounts_StoreId");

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

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.Method)
            .HasColumnType("smallint");
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_CashAccounts_IsActive");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_CashAccounts_Created");
        builder.Property(entity => entity.CreatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }
}
