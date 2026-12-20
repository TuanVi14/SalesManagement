using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Core.Domain.ReadModels;
using SalesManagement.Infrastructure.Persistence.Configurations;

namespace SalesManagement.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<ProductGroup> ProductGroups => Set<ProductGroup>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<PartnerGroup> PartnerGroups => Set<PartnerGroup>();
    public DbSet<Partner> Partners => Set<Partner>();
    public DbSet<CashAccount> CashAccounts => Set<CashAccount>();
    public DbSet<DocumentCounter> DocumentCounters => Set<DocumentCounter>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentLine> DocumentLines => Set<DocumentLine>();
    public DbSet<InventoryCount> InventoryCounts => Set<InventoryCount>();
    public DbSet<InventoryCountLine> InventoryCountLines => Set<InventoryCountLine>();
    public DbSet<OpeningBatch> OpeningBatches => Set<OpeningBatch>();
    public DbSet<OpeningLine> OpeningLines => Set<OpeningLine>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<DebtItem> DebtItems => Set<DebtItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<DebtMovement> DebtMovements => Set<DebtMovement>();
    public DbSet<CashBalance> CashBalances => Set<CashBalance>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportRow> ImportRows => Set<ImportRow>();
    public DbSet<IdempotencyRequest> IdempotencyRequests => Set<IdempotencyRequest>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BackupRun> BackupRuns => Set<BackupRun>();

    public DbSet<StockReconciliation> StockReconciliationRows => Set<StockReconciliation>();
    public DbSet<DebtReconciliation> DebtReconciliationRows => Set<DebtReconciliation>();
    public DbSet<CashReconciliation> CashReconciliationRows => Set<CashReconciliation>();
    public DbSet<DocumentReconciliation> DocumentReconciliationRows => Set<DocumentReconciliation>();
    public DbSet<SalesProfitMovement> SalesProfitMovements => Set<SalesProfitMovement>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // The SQL baseline defines its own set of supporting indexes.
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        IdentityMapping.Configure(modelBuilder);
        CatalogMapping.Configure(modelBuilder);
        DocumentsMapping.Configure(modelBuilder);
        InventoryMapping.Configure(modelBuilder);
        FinanceMapping.Configure(modelBuilder);
        AdministrationMapping.Configure(modelBuilder);
        ReportingViewMapping.Configure(modelBuilder);
    }
}
