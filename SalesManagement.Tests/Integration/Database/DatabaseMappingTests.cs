using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Database;

public sealed class DatabaseMappingTests
{
    [Fact]
    public void MapsAllBaselineTablesAndViews()
    {
        using var context = CreateContext();
        var designModel = context.GetService<IDesignTimeModel>().Model;
        var model = designModel.GetRelationalModel();
        string[] expectedTables =
        [
            "AuditLogs", "AuthSessions", "BackupRuns", "CashAccounts", "CashBalances", "CashMovements",
            "DebtItems", "DebtMovements", "DocumentCounters", "DocumentLines", "Documents",
            "IdempotencyRequests", "ImportBatches", "ImportRows", "InventoryCountLines", "InventoryCounts",
            "OpeningBatches", "OpeningLines", "PartnerGroups", "Partners", "PaymentAllocations", "Payments",
            "Permissions", "ProductGroups", "ProductUnits", "Products", "RolePermissions", "Roles",
            "StockBalances", "StockMovements", "Stores", "Units", "UserRoles", "Users", "Warehouses"
        ];
        string[] expectedViews =
        [
            "vw_CashReconciliation", "vw_DebtReconciliation", "vw_DocumentReconciliation",
            "vw_SalesProfitMovements", "vw_StockReconciliation"
        ];

        Assert.Equal(expectedTables, model.Tables.Select(table => table.Name).Order(StringComparer.Ordinal));
        Assert.Equal(expectedViews, model.Views.Select(view => view.Name).Order(StringComparer.Ordinal));
        Assert.All(model.Tables, table => Assert.Equal("dbo", table.Schema));
        Assert.All(model.Views, view => Assert.Equal("dbo", view.Schema));
        Assert.All(designModel.GetEntityTypes().Where(entity => entity.GetViewName() is not null),
            entity => Assert.Null(entity.FindPrimaryKey()));
    }

    [Fact]
    public void PreservesDocumentAndLedgerConstraints()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var relationalModel = model.GetRelationalModel();
        var documents = relationalModel.FindTable("Documents", "dbo")!;
        var document = Assert.Single(model.GetEntityTypes(), entity => entity.GetTableName() == "Documents");

        var rowVersion = document.FindProperty("RowVersion")!;
        Assert.Equal("rowversion", rowVersion.GetColumnType());
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        Assert.Equal("decimal(19,0)", documents.FindColumn("Total")!.StoreType);
        Assert.Equal("date", documents.FindColumn("BusinessDate")!.StoreType);
        Assert.Contains(documents.CheckConstraints, check => check.Name == "CK_Documents_Amounts");

        var partnerForeignKey = Assert.Single(documents.ForeignKeyConstraints, key => key.Name == "FK_Documents_Partner");
        Assert.Equal(new[] { "StoreId", "PartnerId" }, partnerForeignKey.Columns.Select(column => column.Name));
        Assert.Equal(new[] { "StoreId", "Id" }, partnerForeignKey.PrincipalColumns.Select(column => column.Name));
        Assert.Equal(ReferentialAction.NoAction, partnerForeignKey.OnDeleteAction);

        var numberIndex = Assert.Single(document.GetIndexes(), index => index.GetDatabaseName() == "UX_Documents_Number");
        Assert.True(numberIndex.IsUnique);
        Assert.Equal("Number IS NOT NULL", numberIndex.GetFilter()!.Replace("[", "").Replace("]", ""));
        var periodIndex = Assert.Single(document.GetIndexes(), index => index.GetDatabaseName() == "IX_Documents_Period");
        Assert.Equal(new[] { "PartnerId", "Total", "VoidBusinessDate" }, periodIndex.GetIncludeProperties());

        var stockBalances = relationalModel.FindTable("StockBalances", "dbo")!;
        Assert.Equal(new[] { "StoreId", "WarehouseId", "ProductId" }, stockBalances.PrimaryKey!.Columns.Select(column => column.Name));
        Assert.Equal("decimal(19,6)", stockBalances.FindColumn("QuantityBase")!.StoreType);

        var counters = relationalModel.FindTable("DocumentCounters", "dbo")!;
        Assert.Equal(new[] { "StoreId", "DocType", "BusinessYear" }, counters.PrimaryKey!.Columns.Select(column => column.Name));
    }

    [Theory]
    [InlineData("DocumentLines", "UQ_DocumentLines_DocumentNo", "DocumentId", "LineNo")]
    [InlineData("InventoryCountLines", "UQ_InventoryCountLines_CountProduct", "CountId", "ProductId")]
    public void DraftLineFieldsRemainEditableWithUniquePairs(
        string table, string indexName, string parentId, string editableProperty)
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var entity = Assert.Single(model.GetEntityTypes(), candidate => candidate.GetTableName() == table);
        var index = Assert.Single(entity.GetIndexes(), candidate => candidate.GetDatabaseName() == indexName);

        Assert.True(index.IsUnique);
        Assert.Equal(new[] { parentId, editableProperty }, index.Properties.Select(property => property.Name));
        Assert.Equal(PropertySaveBehavior.Save, entity.FindProperty(editableProperty)!.GetAfterSaveBehavior());
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=True;Encrypt=True;TrustServerCertificate=False")
            .Options;
        return new AppDbContext(options);
    }
}
