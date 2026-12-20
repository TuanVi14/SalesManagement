using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class AdministrationMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureImportBatch(modelBuilder.Entity<ImportBatch>());
        ConfigureImportRow(modelBuilder.Entity<ImportRow>());
        ConfigureIdempotencyRequest(modelBuilder.Entity<IdempotencyRequest>());
        ConfigureAuditLog(modelBuilder.Entity<AuditLog>());
        ConfigureBackupRun(modelBuilder.Entity<BackupRun>());
    }

    private static void ConfigureImportBatch(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.ToTable("ImportBatches", "dbo", table =>
        {
            table.HasCheckConstraint("CK_ImportBatches_Kind", "Kind BETWEEN 1 AND 6");
            table.HasCheckConstraint("CK_ImportBatches_Status", "Status IN(0,1,2,3)");
            table.HasCheckConstraint("CK_ImportBatches_Commit", "Status<>2 OR CommittedAtUtc IS NOT NULL");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_ImportBatches");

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

        builder.HasIndex(entity => new { entity.StoreId, entity.Kind, entity.SourceHash }, "UX_ImportBatches_CommittedHash")
            .IsUnique()
            .HasFilter("Status=2");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.SourceHash)
            .HasColumnType("varchar(128)")
            .HasMaxLength(128)
            .IsUnicode(false);
        builder.Property(entity => entity.Kind)
            .HasColumnType("smallint");
        builder.Property(entity => entity.Status)
            .HasColumnType("smallint")
            .HasDefaultValue(0, "DF_ImportBatches_Status");
        builder.Property(entity => entity.CreatedBy)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_ImportBatches_Created");
        builder.Property(entity => entity.CommittedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureImportRow(EntityTypeBuilder<ImportRow> builder)
    {
        builder.ToTable("ImportRows", "dbo", table =>
        {
            table.HasCheckConstraint("CK_ImportRows_Row", "RowNo>0");
            table.HasCheckConstraint("CK_ImportRows_Json", "ISJSON(Payload)=1");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_ImportRows");
        builder.HasIndex(entity => new { entity.BatchId, entity.RowNo }).IsUnique().HasDatabaseName("UQ_ImportRows_BatchRow");

        builder.HasOne<ImportBatch>()
            .WithMany()
            .HasForeignKey(entity => entity.BatchId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.BatchId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RowNo)
            .HasColumnType("int");
        builder.Property(entity => entity.Payload)
            .HasColumnType("nvarchar(max)");
        builder.Property(entity => entity.ErrorCode)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.NormalizedKey)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
    }

    private static void ConfigureIdempotencyRequest(EntityTypeBuilder<IdempotencyRequest> builder)
    {
        builder.ToTable("IdempotencyRequests", "dbo", table =>
        {
            table.HasCheckConstraint("CK_IdempotencyRequests_Status", "StatusCode BETWEEN 100 AND 599");
            table.HasCheckConstraint("CK_IdempotencyRequests_Json", "ResultJson IS NULL OR ISJSON(ResultJson)=1");
        });

        builder.HasKey(entity => new { entity.StoreId, entity.UserId, entity.Operation, entity.Key }).HasName("PK_IdempotencyRequests");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(entity => entity.StoreId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Operation)
            .HasColumnType("varchar(64)")
            .HasMaxLength(64)
            .IsUnicode(false);
        builder.Property(entity => entity.Key)
            .HasColumnType("uniqueidentifier");
        builder.Property(entity => entity.RequestHash)
            .HasColumnType("varchar(128)")
            .HasMaxLength(128)
            .IsUnicode(false);
        builder.Property(entity => entity.StatusCode)
            .HasColumnType("int");
        builder.Property(entity => entity.ResultRef)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.ResultJson)
            .HasColumnType("nvarchar(max)");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_IdempotencyRequests_Created");
    }

    private static void ConfigureAuditLog(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs", "dbo");

        builder.HasKey(entity => entity.Id).HasName("PK_AuditLogs");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(entity => entity.StoreId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(entity => new { entity.StoreId, entity.OccurredAtUtc }, "IX_AuditLogs_Time");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StoreId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.Action)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.EntityType)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.EntityId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.CorrelationId)
            .HasColumnType("uniqueidentifier");
        builder.Property(entity => entity.OccurredAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_AuditLogs_Occurred");
        builder.Property(entity => entity.Reason)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);
        builder.Property(entity => entity.ChangeSummary)
            .HasColumnType("nvarchar(max)");
    }

    private static void ConfigureBackupRun(EntityTypeBuilder<BackupRun> builder)
    {
        builder.ToTable("BackupRuns", "dbo", table =>
        {
            table.HasCheckConstraint("CK_BackupRuns_Status", "Status IN(0,1,2)");
            table.HasCheckConstraint("CK_BackupRuns_Completed", "Status=0 OR CompletedAtUtc IS NOT NULL");
            table.HasCheckConstraint("CK_BackupRuns_Success", "Status<>1 OR FileName IS NOT NULL");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_BackupRuns");

        builder.HasIndex(entity => entity.StartedAtUtc, "IX_BackupRuns_Time");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.StartedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_BackupRuns_Started");
        builder.Property(entity => entity.CompletedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.Status)
            .HasColumnType("smallint")
            .HasDefaultValue(0, "DF_BackupRuns_Status");
        builder.Property(entity => entity.FileName)
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500);
        builder.Property(entity => entity.Checksum)
            .HasColumnType("varchar(128)")
            .HasMaxLength(128)
            .IsUnicode(false);
        builder.Property(entity => entity.ErrorCode)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.VerifiedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.RestoreTestedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
    }
}
