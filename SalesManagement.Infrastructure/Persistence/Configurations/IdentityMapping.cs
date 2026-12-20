using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Infrastructure.Persistence.Configurations;

internal static class IdentityMapping
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureUser(modelBuilder.Entity<User>());
        ConfigureRole(modelBuilder.Entity<Role>());
        ConfigurePermission(modelBuilder.Entity<Permission>());
        ConfigureUserRole(modelBuilder.Entity<UserRole>());
        ConfigureRolePermission(modelBuilder.Entity<RolePermission>());
        ConfigureAuthSession(modelBuilder.Entity<AuthSession>());
    }

    private static void ConfigureUser(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", "dbo", table =>
        {
            table.HasCheckConstraint("CK_Users_Username", "LEN(TRIM(UsernameNormalized)) > 0 AND SecurityVersion >= 1 AND FailedLoginCount >= 0");
            table.HasCheckConstraint("CK_Users_Hash", "LEN(PasswordHash)>0");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_Users");
        builder.HasIndex(entity => entity.UsernameNormalized).IsUnique().HasDatabaseName("UQ_Users_Username");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.UsernameNormalized)
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100);
        builder.Property(entity => entity.DisplayName)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
        builder.Property(entity => entity.PasswordHash)
            .HasColumnType("nvarchar(512)")
            .HasMaxLength(512);
        builder.Property(entity => entity.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_Users_IsActive");
        builder.Property(entity => entity.MustChangePassword)
            .HasColumnType("bit")
            .HasDefaultValue(true, "DF_Users_MustChange");
        builder.Property(entity => entity.SecurityVersion)
            .HasColumnType("int")
            .HasDefaultValue(1, "DF_Users_SecurityVersion");
        builder.Property(entity => entity.FailedLoginCount)
            .HasColumnType("int")
            .HasDefaultValue(0, "DF_Users_FailedLogin");
        builder.Property(entity => entity.LockoutEndUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_Users_Created");
        builder.Property(entity => entity.UpdatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.RowVersion)
            .HasColumnType("rowversion")
            .IsRowVersion();
    }

    private static void ConfigureRole(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles", "dbo");

        builder.HasKey(entity => entity.Id).HasName("PK_Roles");
        builder.HasIndex(entity => entity.Code).IsUnique().HasDatabaseName("UQ_Roles_Code");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
    }

    private static void ConfigurePermission(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions", "dbo");

        builder.HasKey(entity => entity.Id).HasName("PK_Permissions");
        builder.HasIndex(entity => entity.Code).IsUnique().HasDatabaseName("UQ_Permissions_Code");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.Code)
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50);
        builder.Property(entity => entity.Name)
            .HasColumnType("nvarchar(250)")
            .HasMaxLength(250);
    }

    private static void ConfigureUserRole(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles", "dbo");

        builder.HasKey(entity => new { entity.UserId, entity.RoleId }).HasName("PK_UserRoles");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(entity => entity.RoleId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RoleId)
            .HasColumnType("bigint");
    }

    private static void ConfigureRolePermission(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions", "dbo");

        builder.HasKey(entity => new { entity.RoleId, entity.PermissionId }).HasName("PK_RolePermissions");

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(entity => entity.RoleId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Permission>()
            .WithMany()
            .HasForeignKey(entity => entity.PermissionId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(entity => entity.RoleId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.PermissionId)
            .HasColumnType("bigint");
    }

    private static void ConfigureAuthSession(EntityTypeBuilder<AuthSession> builder)
    {
        builder.ToTable("AuthSessions", "dbo", table =>
        {
            table.HasCheckConstraint("CK_AuthSessions_Expiry", "ExpiresAtUtc > CreatedAtUtc AND SecurityVersion >= 1");
            table.HasCheckConstraint("CK_AuthSessions_Revocation", "RevokedAtUtc IS NULL OR RevokedAtUtc >= CreatedAtUtc");
        });

        builder.HasKey(entity => entity.Id).HasName("PK_AuthSessions");
        builder.HasIndex(entity => entity.RefreshTokenHash).IsUnique().HasDatabaseName("UQ_AuthSessions_Hash");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entity => entity.UserId)
            .HasPrincipalKey(entity => entity.Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(entity => new { entity.UserId, entity.ExpiresAtUtc }, "IX_AuthSessions_User");

        builder.Property(entity => entity.Id)
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(entity => entity.UserId)
            .HasColumnType("bigint");
        builder.Property(entity => entity.RefreshTokenHash)
            .HasColumnType("varchar(128)")
            .HasMaxLength(128)
            .IsUnicode(false);
        builder.Property(entity => entity.ExpiresAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.RevokedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3);
        builder.Property(entity => entity.SecurityVersion)
            .HasColumnType("int");
        builder.Property(entity => entity.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasPrecision(3)
            .HasDefaultValueSql("SYSUTCDATETIME()", "DF_AuthSessions_Created");
    }
}
