using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class DocumentsMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureDocumentCounter(modelBuilder.Entity<DocumentCounter>());
        ConfigureDocument(modelBuilder.Entity<Document>());
        ConfigureDocumentLine(modelBuilder.Entity<DocumentLine>());
    }

    private static void ConfigureDocumentCounter(EntityTypeBuilder<DocumentCounter> builder)
    {
        builder.ToTable("DocumentCounters", "dbo", table =>
        {
            table.HasCheckConstraint("CK_DocumentCounters_Values", "DocType BETWEEN 1 AND 8 AND BusinessYear BETWEEN 1 AND 9999 AND NextNumber>0");
        });

        builder.HasKey(entity => new { entity.StoreId, entity.DocType, entity.BusinessYear }).HasName("PK_DocumentCounters");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(entity => entity.StoreId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.DocType)
            .HasColumnType("smallint");
        builder.Property(entity => entity.BusinessYear)
            .HasColumnType("smallint");
        builder.Property(entity => entity.NextNumber)
            .HasColumnType("bigint")
            .HasDefaultValue(1L, "DF_DocumentCounters_Next");
    }

    private static void ConfigureDocument(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("Documents", "dbo", table =>
        {
            table.HasCheckConstraint("CK_Documents_Type", "DocType IN (1,2,3,4)");
            table.HasCheckConstraint("CK_Documents_Status", "Status IN (0,1,2,3)");
            table.HasCheckConstraint("CK_Documents_Amounts", "Subtotal>=0 AND DiscountAmount>=0 AND DiscountAmount<=Subtotal AND Total=Subtotal-DiscountAmount AND PaidAtPosting>=0 AND PaidAtPosting<=Total");
            table.HasCheckConstraint("CK_Documents_Due", "DueDate IS NULL OR DueDate>=BusinessDate");
            table.HasCheckConstraint("CK_Documents_Partner", "Status NOT IN(1,3) OR (DocType NOT IN(2,4) OR PartnerId IS NOT NULL)");
            table.HasCheckConstraint("CK_Documents_Retail", "Status NOT IN(1,3) OR DocType<>1 OR PartnerId IS NOT NULL OR PaidAtPosting=Total");
            table.HasCheckConstraint("CK_Documents_Original", "(DocType IN(3,4) AND (Status NOT IN(1,3) OR OriginalDocumentId IS NOT NULL)) OR (DocType IN(1,2) AND OriginalDocumentId IS NULL)");
            table.HasCheckConstraint("CK_Documents_NotSelf", "OriginalDocumentId IS NULL OR OriginalDocumentId<>Id");
            table.HasCheckConstraint("CK_Documents_Posted", "Status NOT IN(1,3) OR (Number IS NOT NULL AND PostedAtUtc IS NOT NULL AND PostedBy IS NOT NULL)");
            table.HasCheckConstraint("CK_Documents_Void", "(Status=3 AND VoidedBy IS NOT NULL AND VoidedAtUtc IS NOT NULL AND VoidBusinessDate IS NOT NULL AND VoidBusinessDate>=BusinessDate AND VoidReason IS NOT NULL AND LEN(TRIM(VoidReason))>0) OR (Status<>3 AND VoidedBy IS NULL AND VoidedAtUtc IS NULL AND VoidBusinessDate IS NULL AND VoidReason IS NULL)");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_Documents");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_Documents_StoreId");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(entity => entity.StoreId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.CreatedBy)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UpdatedByUserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.PostedBy)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.VoidedBy)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Partner>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.PartnerId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Documents_Partner");
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.OriginalDocumentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Documents_Original");

        builder.HasIndex(entity => new { entity.StoreId, entity.DocType, entity.Number }, "UX_Documents_Number")
            .IsUnique()
            .HasFilter("Number IS NOT NULL");

        builder.HasIndex(entity => new { entity.StoreId, entity.BusinessDate, entity.DocType, entity.Status }, "IX_Documents_Period")
            .IncludeProperties(entity => new { entity.PartnerId, entity.Total, entity.VoidBusinessDate });

        builder.HasIndex(entity => new { entity.StoreId, entity.PartnerId, entity.BusinessDate }, "IX_Documents_Partner");

        builder.HasIndex(entity => entity.OriginalDocumentId, "IX_Documents_Original");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.DocType)
            .HasColumnType("smallint");
        builder.Property(entity => entity.Number)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Status)
            .HasColumnType("smallint")
            .HasDefaultValue(0, "DF_Documents_Status");
        builder.Property(entity => entity.BusinessDate)
            .HasColumnType("date");
        builder.Property(entity => entity.PostedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.PartnerId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PartnerNameSnapshot)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.PartnerAddressSnapshot)
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500);
        builder.Property(entity => entity.OriginalDocumentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Subtotal)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_Documents_Subtotal");
        builder.Property(entity => entity.DiscountAmount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_Documents_Discount");
        builder.Property(entity => entity.Total)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_Documents_Total");
        builder.Property(entity => entity.PaidAtPosting)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_Documents_Paid");
        builder.Property(entity => entity.DueDate)
            .HasColumnType("date");
        builder.Property(entity => entity.Note)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.CreatedBy)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Documents_Created");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.UpdatedByUserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PostedBy)
            .HasColumnType("bigint");
        builder.Property(entity => entity.VoidedBy)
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

    private static void ConfigureDocumentLine(EntityTypeBuilder<DocumentLine> builder)
    {
        builder.ToTable("DocumentLines", "dbo", table =>
        {
            table.HasCheckConstraint("CK_DocumentLines_Qty", "[LineNo]>0 AND QuantityEntered>0 AND FactorSnapshot>0 AND QuantityBase>0");
            table.HasCheckConstraint("CK_DocumentLines_Money", "UnitPrice>=0 AND GrossAmount>=0 AND AllocatedDiscount>=0 AND AllocatedDiscount<=GrossAmount AND NetAmount=GrossAmount-AllocatedDiscount AND (CostAmount IS NULL OR CostAmount>=0) AND (CostUnitSnapshot IS NULL OR CostUnitSnapshot>=0)");
            table.HasCheckConstraint("CK_DocumentLines_NotSelf", "OriginalLineId IS NULL OR OriginalLineId<>Id");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_DocumentLines");
        builder.HasIndex(entity => new { entity.DocumentId, entity.LineNo }).IsUnique().HasDatabaseName("UQ_DocumentLines_DocumentNo");
        builder.HasAlternateKey(entity => new { entity.StoreId, entity.Id }).HasName("UQ_DocumentLines_StoreId");

        builder.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(entity => entity.UnitId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.DocumentId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DocumentLines_Document");
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.ProductId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DocumentLines_Product");
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.WarehouseId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DocumentLines_Warehouse");
        builder.HasOne<DocumentLine>()
            .WithMany()
            .HasForeignKey(entity => new { entity.StoreId, entity.OriginalLineId })
            .HasPrincipalKey(entity => new { entity.StoreId, entity.Id })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DocumentLines_Original");

        builder.HasIndex(entity => new { entity.ProductId, entity.WarehouseId, entity.DocumentId }, "IX_DocumentLines_ProductWarehouse")
            .IncludeProperties(entity => new { entity.QuantityBase, entity.NetAmount, entity.CostAmount });

        builder.HasIndex(entity => entity.OriginalLineId, "IX_DocumentLines_Original");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.DocumentId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.LineNo)
            .HasColumnType("int");
        builder.Property(entity => entity.ProductId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.WarehouseId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UnitId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.ProductNameSnapshot)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.ProductCodeSnapshot)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.UnitNameSnapshot)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.QuantityEntered)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.FactorSnapshot)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.QuantityBase)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.UnitPrice)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
        builder.Property(entity => entity.IsPromotion)
            .HasColumnType("bit")
            .HasDefaultValue(false, "DF_DocumentLines_Promotion");
        builder.Property(entity => entity.GrossAmount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.AllocatedDiscount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0)
            .HasDefaultValue(0m, "DF_DocumentLines_Discount");
        builder.Property(entity => entity.NetAmount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.OriginalLineId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CostAmount)
            .HasColumnType("decimal(19,0)")
            .HasPrecision(19, 0);
        builder.Property(entity => entity.CostUnitSnapshot)
            .HasColumnType("decimal(19,6)")
            .HasPrecision(19, 6);
    }
}
