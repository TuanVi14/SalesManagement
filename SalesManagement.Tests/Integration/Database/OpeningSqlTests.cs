using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using SalesManagement.Api.Opening;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Imports;
using SalesManagement.Contracts.Imports;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Opening;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Database;

[Collection("Shared T07/T08 posting SQL fixture")]
public sealed class OpeningSqlTests
{
    [OpeningSqlFact]
    public async Task BaseUnitChangeAfterPreviewRequiresNewPreviewAndPostedOpeningProtectsBase()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var store = await db.Stores.SingleAsync();
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var firstUnit = await db.Units.AsNoTracking().FirstAsync(x => x.IsActive);
        var secondUnit = await db.Units.AsNoTracking().FirstAsync(x => x.IsActive && x.Id != firstUnit.Id);
        var marker = "QA-" + Guid.NewGuid().ToString("N")[..14];
        var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "Kho cơ sở", CreatedAtUtc = DateTime.UtcNow };
        var product = new Product { StoreId = store.Id, Code = marker, Name = "Hàng cơ sở",
            BaseUnitId = firstUnit.Id, CreatedAtUtc = DateTime.UtcNow };
        db.AddRange(warehouse, product);
        await db.SaveChangesAsync();
        db.ProductUnits.AddRange(
            new ProductUnit { StoreId = store.Id, ProductId = product.Id, UnitId = firstUnit.Id, FactorToBase = 1, CreatedAtUtc = DateTime.UtcNow },
            new ProductUnit { StoreId = store.Id, ProductId = product.Id, UnitId = secondUnit.Id, FactorToBase = 1, CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var opening = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var catalog = new CatalogService(db, TimeProvider.System);
        var line = new OpeningLineRequest(OpeningKind.Stock, ProductId: product.Id, WarehouseId: warehouse.Id,
            UnitId: firstUnit.Id, QuantityEntered: 1, ValueVnd: 100);
        var input = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), null, [line]);
        var first = Assert.IsType<OpeningBatchResponse>((await opening.PreviewAsync(input, actor.Id, Guid.NewGuid(), CancellationToken.None)).Batch);
        db.ChangeTracker.Clear();
        var original = await catalog.GetProductAsync(product.Id, false, CancellationToken.None);
        var changed = new ProductRequest(original.Code, original.Name, original.GroupId, original.Type, secondUnit.Id,
            original.DefaultSalePrice, null, original.MinStockBase, true, original.RowVersion, original.Units);
        await catalog.SaveProductAsync(product.Id, changed, actor.Id, false, CancellationToken.None);
        db.ChangeTracker.Clear();
        var stale = await Assert.ThrowsAsync<OperationFailure>(() =>
            opening.PostAsync(first.Id, new OpeningPostRequest(first.RowVersion), actor.Id, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(409, stale.Status);
        db.ChangeTracker.Clear();
        var second = Assert.IsType<OpeningBatchResponse>((await opening.PreviewAsync(input, actor.Id, Guid.NewGuid(), CancellationToken.None)).Batch);
        db.ChangeTracker.Clear();
        await opening.PostAsync(second.Id, new OpeningPostRequest(second.RowVersion), actor.Id, Guid.NewGuid(), CancellationToken.None);
        db.ChangeTracker.Clear();
        var current = await catalog.GetProductAsync(product.Id, false, CancellationToken.None);
        var revert = changed with { BaseUnitId = firstUnit.Id, RowVersion = current.RowVersion };
        var conflict = await Assert.ThrowsAsync<CatalogFailure>(() =>
            catalog.SaveProductAsync(product.Id, revert, actor.Id, false, CancellationToken.None));
        Assert.Equal(409, conflict.Status);
        Assert.Equal("base_unit_in_use", conflict.Code);
    }

    [OpeningSqlFact]
    public async Task AllCatalogImportKindsCommitAndRemainTraceable()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var store = await db.Stores.SingleAsync();
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var marker = "Q" + Guid.NewGuid().ToString("N")[..12];
        var service = new ImportService(db, new CatalogService(db, TimeProvider.System),
            new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        async Task Commit(string kind, string[] columns, params string[][] data)
        {
            IReadOnlyList<IReadOnlyList<string>> rows = new[] { columns }.Concat(data).ToArray();
            db.ChangeTracker.Clear();
            var preview = await service.CreateAsync(kind, Guid.NewGuid().ToString("N"), rows, actor.Id, CancellationToken.None);
            Assert.All(preview.Rows, row => Assert.Empty(row.Errors));
            db.ChangeTracker.Clear();
            var result = await service.CommitAsync(preview.Id, new ImportCommitRequest(preview.RowVersion),
                Guid.NewGuid(), actor.Id, CancellationToken.None);
            Assert.Equal("committed", result.Status);
        }
        await Commit("units", ["code", "name"], [marker + "U", "Chai"], [marker + "V", "Thùng"]);
        await Commit("product-groups", ["code", "name", "parentCode"], [marker + "G", "Nhóm hàng", ""]);
        await Commit("partner-groups", ["code", "name"], [marker + "H", "Nhóm đối tác"]);
        await Commit("products", ["code", "name", "groupCode", "type", "baseUnitCode", "barcode", "defaultSalePrice", "minStockBase"],
            [marker + "P", "Nước ép ổi", marker + "G", "", marker + "U", marker + "BC", "12.5", "2.5"]);
        await Commit("product-units", ["productCode", "unitCode", "factorToBase", "barcode"],
            [marker + "P", marker + "V", "12", marker + "BV"]);
        await Commit("partners", ["code", "fullName", "shortName", "phone", "address", "region", "groupCode", "isCustomer", "isSupplier"],
            [marker + "D", "Đối tác thử", "", "", "", "", marker + "H", "true", "true"]);
        await Commit("warehouses", ["code", "name", "isDefault"], [marker + "W", "Kho thử", "false"]);
        await Commit("cash-accounts", ["code", "name", "method"], [marker + "C", "Quỹ thử", "1"]);
        db.ChangeTracker.Clear();
        var product = await db.Products.SingleAsync(x => x.StoreId == store.Id && x.Code == marker + "P");
        Assert.Equal(12.5m, product.DefaultSalePrice);
        Assert.Equal(12m, (await db.ProductUnits.SingleAsync(x => x.ProductId == product.Id && x.Barcode == marker + "BV")).FactorToBase);
        var partner = await db.Partners.SingleAsync(x => x.StoreId == store.Id && x.Code == marker + "D");
        Assert.True(partner.IsCustomer && partner.IsSupplier);
        Assert.True(await db.Warehouses.AnyAsync(x => x.StoreId == store.Id && x.Code == marker + "W"));
        Assert.True(await db.CashAccounts.AnyAsync(x => x.StoreId == store.Id && x.Code == marker + "C" && x.Method == 1));
        db.ChangeTracker.Clear();
        var duplicateCode = marker + "R";
        IReadOnlyList<IReadOnlyList<string>> duplicateRows =
        [
            new[] { "code", "name" },
            new[] { duplicateCode, "Một" },
            new[] { duplicateCode.ToLowerInvariant(), "Hai" }
        ];
        var duplicatePreview = await service.CreateAsync("units", Guid.NewGuid().ToString("N"), duplicateRows, actor.Id, CancellationToken.None);
        Assert.Contains(duplicatePreview.Rows[1].Errors, error => error.Code == "duplicate");
        IReadOnlyList<IReadOnlyList<string>> barcodeRows =
        [
            new[] { "code", "name", "groupCode", "type", "baseUnitCode", "barcode", "defaultSalePrice", "minStockBase" },
            new[] { marker + "Q", "Hàng thử trùng barcode", "", "", marker + "U", marker + "BC", "1", "0" }
        ];
        db.ChangeTracker.Clear();
        var barcodePreview = await service.CreateAsync("products", Guid.NewGuid().ToString("N"), barcodeRows, actor.Id, CancellationToken.None);
        Assert.Contains(Assert.Single(barcodePreview.Rows).Errors, error => error.Field == "barcode");
    }

    [OpeningSqlFact]
    public async Task DifferentKeysCannotOpenSameAccountTwiceConcurrently()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var store = await db.Stores.SingleAsync();
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var account = new CashAccount { StoreId = store.Id, Code = "QA-" + Guid.NewGuid().ToString("N")[..14],
            Name = "Quỹ đồng thời", Method = 1, CreatedAtUtc = DateTime.UtcNow };
        db.CashAccounts.Add(account);
        await db.SaveChangesAsync();
        var service = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var input = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), null,
            [new OpeningLineRequest(OpeningKind.Cash, CashAccountId: account.Id, ValueVnd: 100_000)]);
        var first = Assert.IsType<OpeningBatchResponse>((await service.PreviewAsync(input, actor.Id, Guid.NewGuid(), CancellationToken.None)).Batch);
        db.ChangeTracker.Clear();
        var second = Assert.IsType<OpeningBatchResponse>((await service.PreviewAsync(input, actor.Id, Guid.NewGuid(), CancellationToken.None)).Batch);
        db.ChangeTracker.Clear();
        await using var parallelDb = new AppDbContext(options);
        var parallelService = new OpeningService(parallelDb, new PostingTransaction(parallelDb, TimeProvider.System), TimeProvider.System);
        static async Task<(OpeningBatchResponse? Result, OperationFailure? Error)> TryPost(
            OpeningService service, OpeningBatchResponse batch, long actorId)
        {
            try { return (await service.PostAsync(batch.Id, new OpeningPostRequest(batch.RowVersion), actorId, Guid.NewGuid(), CancellationToken.None), null); }
            catch (OperationFailure error) { return (null, error); }
        }
        var outcomes = await Task.WhenAll(TryPost(service, first, actor.Id), TryPost(parallelService, second, actor.Id));
        Assert.Single(outcomes, x => x.Result is not null);
        Assert.Single(outcomes, x => x.Error?.Status == 409);
        db.ChangeTracker.Clear();
        Assert.Equal(100_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == account.Id)).BalanceVnd);
        Assert.Equal(1, await db.CashMovements.CountAsync(x => x.CashAccountId == account.Id));
    }

    [OpeningSqlFact]
    public async Task ImportRollsBackWhenSecondWriteFails()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var fault = new FailSecondUnitInsert();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).AddInterceptors(fault).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var first = "QA-" + Guid.NewGuid().ToString("N")[..14];
        var second = "QA-" + Guid.NewGuid().ToString("N")[..14];
        IReadOnlyList<IReadOnlyList<string>> rows =
        [
            new[] { "code", "name" }, new[] { first, "Dòng một" }, new[] { second, "Dòng hai" }
        ];
        var service = new ImportService(db, new CatalogService(db, TimeProvider.System),
            new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var preview = await service.CreateAsync("units", Guid.NewGuid().ToString("N"), rows, actor.Id, CancellationToken.None);
        Assert.Equal(2, preview.ValidRows);
        db.ChangeTracker.Clear();
        fault.Enabled = true;
        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            service.CommitAsync(preview.Id, new ImportCommitRequest(preview.RowVersion), Guid.NewGuid(), actor.Id, CancellationToken.None));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(2, fault.Inserts);
        db.ChangeTracker.Clear();
        Assert.False(await db.Units.AnyAsync(x => x.Code == first || x.Code == second));
        Assert.Equal((short)0, (await db.ImportBatches.AsNoTracking().SingleAsync(x => x.Id == preview.Id)).Status);
    }

    private sealed class FailSecondUnitInsert : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public int Inserts { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("INSERT INTO [dbo].[Units]", StringComparison.Ordinal)
                && ++Inserts == 2)
                throw new InvalidOperationException("Simulated second row failure");
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [OpeningSqlFact]
    public async Task ImportPreviewAndReplayPreserveCatalogAtomically()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var marker = "QA-" + Guid.NewGuid().ToString("N")[..14];
        var service = new ImportService(db, new CatalogService(db, TimeProvider.System),
            new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        IReadOnlyList<IReadOnlyList<string>> rows =
        [
            new[] { "code", "name" },
            new[] { marker, "Chai thử nghiệm" }
        ];
        var preview = await service.CreateAsync("units", Guid.NewGuid().ToString("N"), rows, actor.Id, CancellationToken.None);
        Assert.Equal(1, preview.ValidRows);
        Assert.False(await db.Units.AnyAsync(x => x.Code == marker));
        db.ChangeTracker.Clear();
        var key = Guid.NewGuid();
        var request = new ImportCommitRequest(preview.RowVersion);
        var saved = await service.CommitAsync(preview.Id, request, key, actor.Id, CancellationToken.None);
        db.ChangeTracker.Clear();
        var replay = await service.CommitAsync(preview.Id, request, key, actor.Id, CancellationToken.None);
        Assert.Equal(saved.Id, replay.Id);
        Assert.Equal(1, await db.Units.CountAsync(x => x.Code == marker));
        var mismatch = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.CommitAsync(preview.Id, new ImportCommitRequest(new byte[8]), key, actor.Id, CancellationToken.None));
        Assert.Equal(409, mismatch.Status);

        var firstCode = "QA-" + Guid.NewGuid().ToString("N")[..14];
        var secondCode = "QA-" + Guid.NewGuid().ToString("N")[..14];
        IReadOnlyList<IReadOnlyList<string>> changingRows =
        [
            new[] { "code", "name" },
            new[] { firstCode, "Mục thứ nhất" },
            new[] { secondCode, "Mục thứ hai" }
        ];
        db.ChangeTracker.Clear();
        var pending = await service.CreateAsync("units", Guid.NewGuid().ToString("N"), changingRows, actor.Id, CancellationToken.None);
        db.Units.Add(new SalesManagement.Core.Domain.Entities.Unit { Code = secondCode, Name = "Đã tạo đồng thời", CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stale = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.CommitAsync(pending.Id, new ImportCommitRequest(pending.RowVersion), Guid.NewGuid(), actor.Id, CancellationToken.None));
        Assert.Equal(409, stale.Status);
        Assert.False(await db.Units.AnyAsync(x => x.Code == firstCode));
    }

    [OpeningSqlFact]
    public async Task AcceptanceOpeningBalancesReconcileAcrossLedgers()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var store = await db.Stores.SingleAsync();
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var unit = await db.Units.FirstAsync(x => x.IsActive);
        var marker = "QA-" + Guid.NewGuid().ToString("N")[..14];
        var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "Kho kiểm thử", CreatedAtUtc = DateTime.UtcNow };
        var product = new Product { StoreId = store.Id, Code = marker, Name = "SP01", BaseUnitId = unit.Id, CreatedAtUtc = DateTime.UtcNow };
        var customer = new Partner { StoreId = store.Id, Code = marker + "A", FullName = "Khách hàng A", IsCustomer = true, CreatedAtUtc = DateTime.UtcNow };
        var supplier = new Partner { StoreId = store.Id, Code = marker + "B", FullName = "Nhà cung cấp B", IsSupplier = true, CreatedAtUtc = DateTime.UtcNow };
        var dual = new Partner { StoreId = store.Id, Code = marker + "E", FullName = "Cả hai vai trò", IsCustomer = true, IsSupplier = true, CreatedAtUtc = DateTime.UtcNow };
        var carton = new SalesManagement.Core.Domain.Entities.Unit { Code = marker + "T", Name = "Thùng", CreatedAtUtc = DateTime.UtcNow };
        var fractional = new Product { StoreId = store.Id, Code = marker + "F", Name = "Hàng quy đổi", BaseUnitId = unit.Id, CreatedAtUtc = DateTime.UtcNow };
        var cash = new CashAccount { StoreId = store.Id, Code = marker + "C", Name = "Tiền mặt", Method = 1, CreatedAtUtc = DateTime.UtcNow };
        var bank = new CashAccount { StoreId = store.Id, Code = marker + "D", Name = "Chuyển khoản", Method = 2, CreatedAtUtc = DateTime.UtcNow };
        db.AddRange(warehouse, product, customer, supplier, dual, carton, fractional, cash, bank);
        await db.SaveChangesAsync();
        db.ProductUnits.Add(new ProductUnit { StoreId = store.Id, ProductId = fractional.Id, UnitId = carton.Id,
            FactorToBase = 12m, CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var service = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        foreach (var invalid in new[]
        {
            new OpeningLineRequest(OpeningKind.Stock, ProductId: fractional.Id, WarehouseId: warehouse.Id, UnitId: carton.Id, QuantityEntered: -1, ValueVnd: 1),
            new OpeningLineRequest(OpeningKind.Stock, ProductId: fractional.Id, WarehouseId: warehouse.Id, UnitId: carton.Id, QuantityEntered: 0, ValueVnd: 1),
            new OpeningLineRequest(OpeningKind.Stock, ProductId: fractional.Id, WarehouseId: warehouse.Id, UnitId: carton.Id, QuantityEntered: 1, ValueVnd: -1),
            new OpeningLineRequest(OpeningKind.Stock, ProductId: fractional.Id, WarehouseId: warehouse.Id, UnitId: carton.Id, QuantityEntered: 10000000000000m, ValueVnd: 1)
        })
        {
            db.ChangeTracker.Clear();
            var invalidPreview = await service.PreviewAsync(new OpeningPreviewRequest(new DateOnly(2026, 12, 20), null, [invalid]),
                actor.Id, Guid.NewGuid(), CancellationToken.None);
            Assert.Null(invalidPreview.Batch);
            Assert.NotEmpty(Assert.Single(invalidPreview.Lines).Errors);
        }
        var request = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), "Dữ liệu kiểm thử",
        [
            new(OpeningKind.Stock, ProductId: product.Id, WarehouseId: warehouse.Id, UnitId: unit.Id, QuantityEntered: 10, ValueVnd: 400_000),
            new(OpeningKind.Receivable, PartnerId: customer.Id, ValueVnd: 300_000),
            new(OpeningKind.Payable, PartnerId: supplier.Id, ValueVnd: 500_000),
            new(OpeningKind.Receivable, PartnerId: dual.Id, ValueVnd: 120_000),
            new(OpeningKind.Payable, PartnerId: dual.Id, ValueVnd: 230_000),
            new(OpeningKind.Stock, ProductId: fractional.Id, WarehouseId: warehouse.Id, UnitId: carton.Id, QuantityEntered: 2.5m, ValueVnd: 600_000),
            new(OpeningKind.Cash, CashAccountId: cash.Id, ValueVnd: 1_000_000),
            new(OpeningKind.Cash, CashAccountId: bank.Id, ValueVnd: 2_000_000)
        ]);
        var preview = await service.PreviewAsync(request, actor.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.All(preview.Lines, row => Assert.Empty(row.Errors));
        var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
        db.ChangeTracker.Clear();
        var key = Guid.NewGuid();
        var post = new OpeningPostRequest(batch.RowVersion);
        await service.PostAsync(batch.Id, post, actor.Id, key, CancellationToken.None);
        db.ChangeTracker.Clear();
        await service.PostAsync(batch.Id, post, actor.Id, key, CancellationToken.None);
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == product.Id && x.WarehouseId == warehouse.Id);
        Assert.Equal(10m, stock.QuantityBase);
        Assert.Equal(400_000m, stock.ValueVnd);
        Assert.Equal(40_000m, stock.ValueVnd / stock.QuantityBase);
        Assert.Equal(300_000m, (await db.DebtItems.SingleAsync(x => x.PartnerId == customer.Id)).OutstandingAmount);
        Assert.Equal(500_000m, (await db.DebtItems.SingleAsync(x => x.PartnerId == supplier.Id)).OutstandingAmount);
        var dualDebt = await db.DebtItems.Where(x => x.PartnerId == dual.Id).ToListAsync();
        Assert.Equal(120_000m, Assert.Single(dualDebt, x => x.Direction == 1).OutstandingAmount);
        Assert.Equal(230_000m, Assert.Single(dualDebt, x => x.Direction == 2).OutstandingAmount);
        var converted = await db.StockBalances.SingleAsync(x => x.ProductId == fractional.Id && x.WarehouseId == warehouse.Id);
        Assert.Equal(30m, converted.QuantityBase);
        Assert.Equal(600_000m, converted.ValueVnd);
        Assert.False(await db.SalesProfitMovements.AnyAsync(x => x.ProductId == product.Id || x.ProductId == fractional.Id));
        Assert.Contains(await db.AuditLogs.Where(x => x.EntityType == "OpeningBatch" && x.EntityId == batch.Id).ToListAsync(),
            log => log.Action == "OpeningPosted" && log.UserId == actor.Id && log.CorrelationId != Guid.Empty);
        Assert.Equal(3_000_000m, await db.CashBalances.Where(x => x.CashAccountId == cash.Id || x.CashAccountId == bank.Id).SumAsync(x => x.BalanceVnd));
        Assert.True((await service.ReconcileAsync(batch.Id, CancellationToken.None)).Matches);
        db.ChangeTracker.Clear();
        var duplicateStock = await service.PreviewAsync(new OpeningPreviewRequest(request.BusinessDate, null, [request.Lines[0]]),
            actor.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(duplicateStock.Batch);
        Assert.Contains(Assert.Single(duplicateStock.Lines).Errors, error => error.Code == "opening_stock_already_in_use");
        var historicalProduct = new Product
        {
            StoreId = store.Id, Code = marker + "H", Name = "Hàng đã có chứng từ",
            BaseUnitId = unit.Id, CreatedAtUtc = DateTime.UtcNow
        };
        db.Products.Add(historicalProduct);
        await db.SaveChangesAsync();
        var postedAt = DateTime.UtcNow;
        var postedDocument = new Document
        {
            StoreId = store.Id, DocType = 1, Number = marker + "-SALE", Status = 1,
            BusinessDate = request.BusinessDate, PartnerId = customer.Id, PartnerNameSnapshot = customer.FullName,
            CreatedBy = actor.Id, PostedBy = actor.Id, PostedAtUtc = postedAt, Subtotal = 100, Total = 100
        };
        db.Documents.Add(postedDocument);
        await db.SaveChangesAsync();
        db.DocumentLines.Add(new DocumentLine
        {
            StoreId = store.Id, DocumentId = postedDocument.Id, LineNo = 1, ProductId = historicalProduct.Id,
            WarehouseId = warehouse.Id, UnitId = unit.Id, ProductNameSnapshot = historicalProduct.Name,
            ProductCodeSnapshot = historicalProduct.Code, UnitNameSnapshot = unit.Name,
            QuantityEntered = 1, FactorSnapshot = 1, QuantityBase = 1, UnitPrice = 100, GrossAmount = 100, NetAmount = 100
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var overlap = await service.PreviewAsync(new OpeningPreviewRequest(request.BusinessDate, null,
            [new OpeningLineRequest(OpeningKind.Stock, ProductId: historicalProduct.Id, WarehouseId: warehouse.Id,
                UnitId: unit.Id, QuantityEntered: 1, ValueVnd: 100)]), actor.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(overlap.Batch);
        Assert.Contains(Assert.Single(overlap.Lines).Errors, error => error.Code == "opening_stock_already_in_use");
    }

    [OpeningSqlFact]
    public async Task CashOpeningReplayAndCrossBatchDuplicateAreAtomic()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var store = await db.Stores.SingleAsync();
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var account = new CashAccount
        {
            StoreId = store.Id, Code = "QA-" + Guid.NewGuid().ToString("N")[..16],
            Name = "Quỹ kiểm thử", Method = 1, CreatedAtUtc = DateTime.UtcNow
        };
        db.CashAccounts.Add(account);
        await db.SaveChangesAsync();
        var service = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var request = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), null,
            [new OpeningLineRequest(OpeningKind.Cash, CashAccountId: account.Id, ValueVnd: 1_000_000)]);
        var preview = await service.PreviewAsync(request, actor.Id, Guid.NewGuid(), CancellationToken.None);
        var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
        Assert.False(await db.CashBalances.AnyAsync(x => x.CashAccountId == account.Id));
        db.ChangeTracker.Clear();
        var key = Guid.NewGuid();
        var post = new OpeningPostRequest(batch.RowVersion);
        await using var parallelDb = new AppDbContext(options);
        var parallelService = new OpeningService(parallelDb, new PostingTransaction(parallelDb, TimeProvider.System), TimeProvider.System);
        var simultaneous = await Task.WhenAll(
            service.PostAsync(batch.Id, post, actor.Id, key, CancellationToken.None),
            parallelService.PostAsync(batch.Id, post, actor.Id, key, CancellationToken.None));
        var result = simultaneous[0];
        Assert.Equal(result.Id, simultaneous[1].Id);
        db.ChangeTracker.Clear();
        var replay = await service.PostAsync(batch.Id, post, actor.Id, key, CancellationToken.None);
        Assert.Equal(result.Id, replay.Id);
        Assert.Equal(1_000_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == account.Id)).BalanceVnd);
        Assert.Equal(1, await db.CashMovements.CountAsync(x => x.CashAccountId == account.Id));
        var changed = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.PostAsync(batch.Id, new OpeningPostRequest(new byte[8]), actor.Id, key, CancellationToken.None));
        Assert.Equal(409, changed.Status);
        Assert.Equal("IDEMPOTENCY_MISMATCH", changed.Code);
        var duplicate = await service.PreviewAsync(request, actor.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(duplicate.Batch);
        Assert.NotEmpty(Assert.Single(duplicate.Lines).Errors);
        Assert.True((await service.ReconcileAsync(batch.Id, CancellationToken.None)).Matches);

        var emptyAccount = new CashAccount
        {
            StoreId = store.Id, Code = "QA-" + Guid.NewGuid().ToString("N")[..16],
            Name = "Quỹ đầu kỳ bằng không", Method = 2, CreatedAtUtc = DateTime.UtcNow
        };
        db.CashAccounts.Add(emptyAccount);
        await db.SaveChangesAsync();
        var zeroRequest = request with
        {
            Lines = [new OpeningLineRequest(OpeningKind.Cash, CashAccountId: emptyAccount.Id, ValueVnd: 0)]
        };
        var zeroPreview = await service.PreviewAsync(zeroRequest, actor.Id, Guid.NewGuid(), CancellationToken.None);
        var zeroBatch = Assert.IsType<OpeningBatchResponse>(zeroPreview.Batch);
        db.ChangeTracker.Clear();
        await service.PostAsync(zeroBatch.Id, new OpeningPostRequest(zeroBatch.RowVersion),
            actor.Id, Guid.NewGuid(), CancellationToken.None);
        db.ChangeTracker.Clear();
        Assert.Equal(0, await db.CashMovements.CountAsync(x => x.CashAccountId == emptyAccount.Id));
        var duplicateZero = await service.PreviewAsync(zeroRequest, actor.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(duplicateZero.Batch);
        Assert.NotEmpty(Assert.Single(duplicateZero.Lines).Errors);
    }
}

internal sealed class OpeningSqlFactAttribute : FactAttribute
{
    public const string Variable = "SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION";
    public OpeningSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to use the isolated T07 SQL fixture.";
    }
}
