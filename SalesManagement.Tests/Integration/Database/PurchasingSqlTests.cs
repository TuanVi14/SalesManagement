using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesManagement.Api.Opening;
using SalesManagement.Api.Purchasing;
using SalesManagement.Contracts.Opening;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Database;

// Opening and purchasing tests can share the same store and document counters.
[Collection("Shared T07/T08 posting SQL fixture")]
public sealed class PurchasingSqlTests
{
    [PurchasingSqlFact]
    public async Task MultipleUnitsForSameProductMaintainSnapshotsAndStock()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var store = await db.Stores.SingleAsync();
        var carton = new SalesManagement.Core.Domain.Entities.Unit
        {
            Code = "QA08-" + Guid.NewGuid().ToString("N")[..12], Name = "Thùng QA", CreatedAtUtc = DateTime.UtcNow
        };
        db.Units.Add(carton);
        await db.SaveChangesAsync();
        db.ProductUnits.Add(new ProductUnit { StoreId = store.Id, ProductId = fixture.ProductId,
            UnitId = carton.Id, FactorToBase = 12m, CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var input = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null, null, null, 0, null,
        [
            new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, carton.Id, 2.5m, 120m),
            new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 1m, 10m)
        ]);
        var draft = await service.CreateAsync(input, fixture.ActorId, CancellationToken.None);
        Assert.Equal(310m, draft.Total);
        db.ChangeTracker.Clear();
        var posted = await service.PostAsync(draft.Id, new PostPurchaseRequest(draft.RowVersion), fixture.ActorId,
            Guid.NewGuid(), CancellationToken.None);
        var line = Assert.Single(posted.Lines, row => row.UnitId == carton.Id);
        Assert.Equal(12m, line.FactorToBase);
        Assert.Equal(30m, line.QuantityBase);
        db.ChangeTracker.Clear();
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(41m, stock.QuantityBase);
        Assert.Equal(400_310m, stock.ValueVnd);
        Assert.Equal(10m, (await db.Products.AsNoTracking().SingleAsync(x => x.Id == fixture.ProductId)).LastPurchasePrice);
        var ledger = await db.StockMovements.Where(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId).ToListAsync();
        Assert.Equal(stock.QuantityBase, ledger.Sum(x => x.QuantityDelta));
        Assert.Equal(stock.ValueVnd, ledger.Sum(x => x.ValueDelta));
        var currentProduct = await db.Products.SingleAsync(x => x.Id == fixture.ProductId);
        currentProduct.Name = "Tên mới sau ghi sổ";
        currentProduct.IsActive = false;
        var currentSupplier = await db.Partners.SingleAsync(x => x.Id == fixture.SupplierId);
        currentSupplier.FullName = "Tên NCC mới sau ghi sổ";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var reopened = await service.GetAsync(draft.Id, CancellationToken.None);
        Assert.Equal(posted.PartnerName, reopened.PartnerName);
        Assert.Equal(posted.Lines.Select(x => x.ProductName), reopened.Lines.Select(x => x.ProductName));
        var inactive = await Assert.ThrowsAsync<OperationFailure>(() => service.CreateAsync(input, fixture.ActorId, CancellationToken.None));
        Assert.Equal(422, inactive.Status);
    }

    [PurchasingSqlFact]
    public async Task TwoKeysCannotPostSamePurchaseTwiceConcurrently()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var draft = await service.CreateAsync(new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21),
            null, null, null, null, 200_000, fixture.CashId,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10, 50_000)]),
            fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(db.Database.GetConnectionString()).Options;
        await using var secondDb = new AppDbContext(options);
        var secondService = new PurchasingService(secondDb, new PostingTransaction(secondDb, TimeProvider.System), TimeProvider.System);
        static async Task<(PurchaseDocumentResponse? Result, OperationFailure? Error)> TryPost(
            PurchasingService current, PurchaseDocumentResponse value, long actor)
        {
            try { return (await current.PostAsync(value.Id, new PostPurchaseRequest(value.RowVersion), actor, Guid.NewGuid(), CancellationToken.None), null); }
            catch (OperationFailure error) { return (null, error); }
        }
        var outcomes = await Task.WhenAll(TryPost(service, draft, fixture.ActorId), TryPost(secondService, draft, fixture.ActorId));
        Assert.Single(outcomes, outcome => outcome.Result is not null);
        Assert.Single(outcomes, outcome => outcome.Error?.Status == 409);
        db.ChangeTracker.Clear();
        Assert.Equal(20m, (await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId)).QuantityBase);
        Assert.Equal(1, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
        Assert.Equal(1, await db.Payments.CountAsync(x => x.SourceDocumentId == draft.Id));
        Assert.Equal(1, await db.DebtItems.CountAsync(x => x.SourceDocumentId == draft.Id));
    }

    [PurchasingSqlFact]
    public async Task PurchaseHttpLostResponseCanBeRecoveredAndPermissionsEnforced()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        using var factory = new PurchaseFactory(db.Database.GetConnectionString()!);
        using var http = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var unauthorized = await http.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        http.DefaultRequestHeaders.Add("X-Purchase-Qa", "cashier");
        using var forbidden = await http.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        http.DefaultRequestHeaders.Remove("X-Purchase-Qa");
        http.DefaultRequestHeaders.Add("X-Purchase-Qa", "warehouse");
        http.DefaultRequestHeaders.Add("X-Purchase-Actor", fixture.ActorId.ToString());
        var input = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null, null, null, 200_000, fixture.CashId,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10, 50_000)]);
        using var create = await http.PostAsJsonAsync("/api/v1/documents", input);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var draft = Assert.IsType<PurchaseDocumentResponse>(await create.Content.ReadFromJsonAsync<PurchaseDocumentResponse>());
        var key = Guid.NewGuid().ToString("D");
        var request = new PostPurchaseRequest(draft.RowVersion);
        using var lost = new HttpClient(new LoseResponse(factory.Server.CreateHandler())) { BaseAddress = new Uri("https://localhost") };
        lost.DefaultRequestHeaders.Add("X-Purchase-Qa", "warehouse");
        lost.DefaultRequestHeaders.Add("X-Purchase-Actor", fixture.ActorId.ToString());
        lost.DefaultRequestHeaders.Add("Idempotency-Key", key);
        await Assert.ThrowsAsync<HttpRequestException>(() => lost.PostAsJsonAsync($"/api/v1/documents/{draft.Id}/post", request));
        db.ChangeTracker.Clear();
        var before = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId);
        Assert.Equal(20m, before.QuantityBase);
        Assert.Equal(900_000m, before.ValueVnd);
        Assert.Equal(1, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
        Assert.Equal(1, await db.Payments.CountAsync(x => x.SourceDocumentId == draft.Id));
        using var status = await http.GetAsync($"/api/v1/documents/{draft.Id}");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        var json = await status.Content.ReadAsStringAsync();
        Assert.DoesNotContain("costOfGoodsSold", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("costUnitSnapshot", json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, Assert.IsType<PurchaseDocumentResponse>(System.Text.Json.JsonSerializer.Deserialize<PurchaseDocumentResponse>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))).Status);
        http.DefaultRequestHeaders.Add("Idempotency-Key", key);
        using var retry = await http.PostAsJsonAsync($"/api/v1/documents/{draft.Id}/post", request);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(draft.Id, Assert.IsType<PurchaseDocumentResponse>(await retry.Content.ReadFromJsonAsync<PurchaseDocumentResponse>()).Id);
        db.ChangeTracker.Clear();
        Assert.Equal(900_000m, (await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId)).ValueVnd);
        Assert.Equal(1, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
        Assert.Equal(1, await db.Payments.CountAsync(x => x.SourceDocumentId == draft.Id));
        Assert.Equal(1, await db.AuditLogs.CountAsync(x => x.EntityId == draft.Id && x.Action == "PurchasePosted"));
    }

    private sealed class PurchaseFactory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:SalesManagement"] = connection }));
            builder.ConfigureServices(services =>
                services.AddAuthentication("PurchaseQa").AddScheme<AuthenticationSchemeOptions, PurchaseHandler>("PurchaseQa", null));
        }
    }

    private sealed class PurchaseHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Purchase-Qa", out var caller))
                return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, Request.Headers["X-Purchase-Actor"].FirstOrDefault() ?? "0"),
                new("pwd_change", "false"),
                new("perm", caller == "warehouse" ? "PurchasePost" : "CatalogRead")
            };
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
        }
    }

    private sealed class LoseResponse(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var response = await base.SendAsync(request, cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            throw new HttpRequestException("Simulated post-commit response loss.");
        }
    }

    [PurchasingSqlFact]
    public async Task ConcurrentPurchasesOfSameStockReconcileAndRoundDecimal()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var firstInput = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null, null, null, 0, null,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10, 50_000)]);
        var secondInput = firstInput with { Lines = [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 2.5m, 10.2m)], DiscountPercent = 10 };
        var first = await service.CreateAsync(firstInput, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var second = await service.CreateAsync(secondInput, fixture.ActorId, CancellationToken.None);
        Assert.Equal(26m, second.Subtotal);
        Assert.Equal(3m, second.DiscountAmount);
        Assert.Equal(23m, second.Total);
        db.ChangeTracker.Clear();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(db.Database.GetConnectionString()).Options;
        await using var otherDb = new AppDbContext(options);
        var otherService = new PurchasingService(otherDb, new PostingTransaction(otherDb, TimeProvider.System), TimeProvider.System);
        var results = await Task.WhenAll(
            service.PostAsync(first.Id, new PostPurchaseRequest(first.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None),
            otherService.PostAsync(second.Id, new PostPurchaseRequest(second.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None));
        Assert.All(results, result => Assert.Equal(1, result.Status));
        db.ChangeTracker.Clear();
        var balance = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(22.5m, balance.QuantityBase);
        Assert.Equal(900_023m, balance.ValueVnd);
        var ledger = await db.StockMovements.Where(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId).ToListAsync();
        Assert.Equal(balance.QuantityBase, ledger.Sum(x => x.QuantityDelta));
        Assert.Equal(balance.ValueVnd, ledger.Sum(x => x.ValueDelta));
    }

    [PurchasingSqlFact]
    public async Task BackdatedAndInsufficientCashPostsLeaveAllBalancesUntouched()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var purchase = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 19), null, null,
            null, null, 0, null, [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 1, 2_000_000)]);
        var oldDraft = await service.CreateAsync(purchase, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var oldError = await Assert.ThrowsAsync<OperationFailure>(() => service.PostAsync(
            oldDraft.Id, new PostPurchaseRequest(oldDraft.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(409, oldError.Status);
        db.ChangeTracker.Clear();
        var high = purchase with { BusinessDate = new DateOnly(2026, 12, 21), PaidAmount = 2_000_000, CashAccountId = fixture.CashId };
        var highDraft = await service.CreateAsync(high, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var cashError = await Assert.ThrowsAsync<OperationFailure>(() => service.PostAsync(
            highDraft.Id, new PostPurchaseRequest(highDraft.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None));
        Assert.True(cashError.Status is 409 or 422);
        db.ChangeTracker.Clear();
        Assert.Equal(10m, (await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId)).QuantityBase);
        Assert.Equal(1_000_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        Assert.False(await db.DebtItems.AnyAsync(x => x.SourceDocumentId == oldDraft.Id || x.SourceDocumentId == highDraft.Id));
    }

    [PurchasingSqlFact]
    public async Task SeparatePayableDoesNotBlockEarlierPurchaseForDifferentStock()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var original = await db.Products.AsNoTracking().SingleAsync(x => x.Id == fixture.ProductId);
        var secondProduct = new Product { StoreId = original.StoreId, Code = "QA08-" + Guid.NewGuid().ToString("N")[..12],
            Name = "Hàng độc lập", BaseUnitId = fixture.UnitId, CreatedAtUtc = DateTime.UtcNow };
        db.Products.Add(secondProduct);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var later = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null, null, null, 0, null,
            [new PurchaseLineRequest(secondProduct.Id, fixture.WarehouseId, fixture.UnitId, 1, 100)]);
        var draftLater = await service.CreateAsync(later, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        await service.PostAsync(draftLater.Id, new PostPurchaseRequest(draftLater.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        db.ChangeTracker.Clear();
        var earlier = later with
        {
            BusinessDate = new DateOnly(2026, 12, 20),
            Lines = [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 1, 100)]
        };
        var draftEarlier = await service.CreateAsync(earlier, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var result = await service.PostAsync(draftEarlier.Id, new PostPurchaseRequest(draftEarlier.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(1, result.Status);
        Assert.Equal(2, await db.DebtItems.CountAsync(x => x.SourceDocumentId == draftLater.Id || x.SourceDocumentId == draftEarlier.Id));
    }

    [PurchasingSqlFact]
    public async Task CompetingPurchasesCannotOverdrawCashAndMaintainStock()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var firstService = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var purchase = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null,
            null, null, 700_000m, fixture.CashId,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10m, 70_000m)]);
        var first = await firstService.CreateAsync(purchase, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var second = await firstService.CreateAsync(purchase, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        using var factory = new PurchaseFactory(db.Database.GetConnectionString()!);
        using var firstHttp = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var secondHttp = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrivals = 0;
        async Task<HttpStatusCode> Post(HttpClient http, PurchaseDocumentResponse draft)
        {
            http.DefaultRequestHeaders.Add("X-Purchase-Qa", "warehouse");
            http.DefaultRequestHeaders.Add("X-Purchase-Actor", fixture.ActorId.ToString());
            http.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            if (Interlocked.Increment(ref arrivals) == 2) ready.SetResult();
            await go.Task;
            using var response = await http.PostAsJsonAsync($"/api/v1/documents/{draft.Id}/post", new PostPurchaseRequest(draft.RowVersion));
            return response.StatusCode;
        }
        var firstPost = Post(firstHttp, first);
        var secondPost = Post(secondHttp, second);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
        go.SetResult();
        var responses = await Task.WhenAll(firstPost, secondPost);
        Assert.Single(responses, item => item == HttpStatusCode.OK);
        Assert.Single(responses, item => item == HttpStatusCode.Conflict);
        var winner = responses[0] == HttpStatusCode.OK ? first.Id : second.Id;
        var loser = winner == first.Id ? second.Id : first.Id;
        Assert.Equal(0, (await db.Documents.AsNoTracking().SingleAsync(x => x.Id == loser)).Status);
        var losingPayment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == loser);
        Assert.Equal(0, losingPayment.Status);
        Assert.Null(losingPayment.Number);
        Assert.False(await db.CashMovements.AnyAsync(x => x.PaymentId == losingPayment.Id));
        Assert.False(await db.DebtItems.AnyAsync(x => x.SourceDocumentId == loser || x.SourceDocumentId == winner));
        Assert.False(await db.AuditLogs.AnyAsync(x => x.EntityId == loser && x.Action == "PurchasePosted"));
        db.ChangeTracker.Clear();
        Assert.Equal(300_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(20m, stock.QuantityBase);
        Assert.Equal(1_100_000m, stock.ValueVnd);
        Assert.Equal(1, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
    }

    [PurchasingSqlFact]
    public async Task DiscountsStaleDraftAndOpeningOverlapAreProtected()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var input = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null,
            2m, null, 0m, null,
            [
                new(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 1m, 1m),
                new(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 1m, 1m),
                new(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 1m, 1m)
            ]);
        var draft = await service.CreateAsync(input, fixture.ActorId, CancellationToken.None);
        Assert.Equal(new[] { 1m, 1m, 0m }, draft.Lines.OrderBy(x => x.LineNo).Select(x => x.AllocatedDiscount));
        var reopened = await service.GetAsync(draft.Id, CancellationToken.None);
        Assert.Equal(draft.Total, reopened.Total);
        Assert.Equal(draft.DiscountAmount, reopened.DiscountAmount);
        db.ChangeTracker.Clear();
        var updated = await service.UpdateAsync(draft.Id, input with { Note = "đã sửa", ExpectedVersion = draft.RowVersion },
            fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var stale = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.UpdateAsync(draft.Id, input with { ExpectedVersion = draft.RowVersion }, fixture.ActorId, CancellationToken.None));
        Assert.Equal(409, stale.Status);
        db.ChangeTracker.Clear();
        await service.PostAsync(draft.Id, new PostPurchaseRequest(updated.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        db.ChangeTracker.Clear();
        var postedEdit = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.UpdateAsync(draft.Id, input with { ExpectedVersion = updated.RowVersion }, fixture.ActorId, CancellationToken.None));
        Assert.Equal(409, postedEdit.Status);
        db.ChangeTracker.Clear();
        var opening = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var preview = await opening.PreviewAsync(new OpeningPreviewRequest(new DateOnly(2026, 12, 21), null,
            [new OpeningLineRequest(OpeningKind.Stock, ProductId: fixture.ProductId, WarehouseId: fixture.WarehouseId,
                UnitId: fixture.UnitId, QuantityEntered: 1, ValueVnd: 1)]), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(preview.Batch);
        Assert.NotEmpty(Assert.Single(preview.Lines).Errors);
        var storeId = await db.Stores.Select(x => x.Id).SingleAsync();
        var newWarehouse = new Warehouse { StoreId = storeId, Code = "QA08-" + Guid.NewGuid().ToString("N")[..12],
            Name = "Kho chưa có số dư đầu kỳ", CreatedAtUtc = DateTime.UtcNow };
        db.Warehouses.Add(newWarehouse);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var laterInput = input with
        {
            DiscountAmount = null,
            Lines = [new PurchaseLineRequest(fixture.ProductId, newWarehouse.Id, fixture.UnitId, 1, 100)]
        };
        var later = await service.CreateAsync(laterInput, fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        await service.PostAsync(later.Id, new PostPurchaseRequest(later.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        db.ChangeTracker.Clear();
        Assert.False(await db.OpeningLines.AnyAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == newWarehouse.Id));
        var overlap = await opening.PreviewAsync(new OpeningPreviewRequest(new DateOnly(2026, 12, 21), null,
            [new OpeningLineRequest(OpeningKind.Stock, ProductId: fixture.ProductId, WarehouseId: newWarehouse.Id,
                UnitId: fixture.UnitId, QuantityEntered: 1, ValueVnd: 1)]), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(overlap.Batch);
        Assert.Contains(Assert.Single(overlap.Lines).Errors, item => item.Code == "opening_stock_already_in_use");
    }

    [PurchasingSqlTheory]
    [InlineData("DebtItems")]
    [InlineData("CashMovements")]
    [InlineData("IdempotencyRequests")]
    public async Task PostingFailureAfterStockWorkRollsBackAllEffects(string table)
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var draft = await service.CreateAsync(new PurchaseDraftRequest(
            fixture.SupplierId, new DateOnly(2026, 12, 21), null, null, null, null, 200_000m, fixture.CashId,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10m, 50_000m)]),
            fixture.ActorId, CancellationToken.None);
        var storeId = await db.Stores.Select(x => x.Id).SingleAsync();
        async Task<Dictionary<(short DocType, short BusinessYear), long>> ReadCountersAsync() =>
            (await db.DocumentCounters.AsNoTracking().Where(x => x.StoreId == storeId).ToListAsync())
                .ToDictionary(x => (x.DocType, x.BusinessYear), x => x.NextNumber);
        var countersBefore = await ReadCountersAsync();
        var key = Guid.NewGuid();
        var fault = new FailInsert(table);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(db.Database.GetConnectionString()).AddInterceptors(fault).Options;
        await using var failureDb = new AppDbContext(options);
        var failureService = new PurchasingService(failureDb, new PostingTransaction(failureDb, TimeProvider.System), TimeProvider.System);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => failureService.PostAsync(
            draft.Id, new PostPurchaseRequest(draft.RowVersion), fixture.ActorId, key, CancellationToken.None));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.True(fault.Triggered);
        db.ChangeTracker.Clear();
        var countersAfterFailure = await ReadCountersAsync();
        Assert.Equal(countersBefore.OrderBy(x => x.Key), countersAfterFailure.OrderBy(x => x.Key));
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(10m, stock.QuantityBase);
        Assert.Equal(400_000m, stock.ValueVnd);
        Assert.Equal(1_000_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        Assert.Empty(await db.DebtItems.Where(x => x.SourceDocumentId == draft.Id).ToListAsync());
        var rolledBackDocument = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == draft.Id);
        Assert.Equal(0, rolledBackDocument.Status);
        Assert.Null(rolledBackDocument.Number);
        Assert.Equal(0, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == draft.Id);
        Assert.Equal(0, payment.Status);
        Assert.Null(payment.Number);
        Assert.False(await db.CashMovements.AnyAsync(x => x.PaymentId == payment.Id));
        Assert.False(await db.DebtMovements.AnyAsync(x => x.SourceDocumentId == draft.Id));
        Assert.False(await db.AuditLogs.AnyAsync(x => x.EntityId == draft.Id && x.Action == "PurchasePosted"));
        Assert.False(await db.IdempotencyRequests.AnyAsync(x => x.Key == key));
        var retry = await service.PostAsync(draft.Id, new PostPurchaseRequest(draft.RowVersion), fixture.ActorId, key, CancellationToken.None);
        Assert.Equal(1, retry.Status);
        var expectedCounters = new Dictionary<(short DocType, short BusinessYear), long>(countersBefore);
        foreach (var docType in new short[] { 2, 6 }) // Purchase (MH), cash expense (PC).
        {
            var counterKey = (docType, (short)2026);
            var next = countersBefore.GetValueOrDefault(counterKey, 1L);
            var expectedNumber = FormattableString.Invariant($"{(docType == 2 ? "MH" : "PC")}-2026-{next:D6}");
            Assert.Equal(expectedNumber, docType == 2 ? retry.Number : retry.PaymentNumber);
            expectedCounters[counterKey] = next + 1;
        }
        Assert.Equal(expectedCounters.OrderBy(x => x.Key), (await ReadCountersAsync()).OrderBy(x => x.Key));
        Assert.Equal(1, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
        Assert.Equal(1, await db.CashMovements.CountAsync(x => x.PaymentId == payment.Id));
    }

    private sealed class FailInsert(string table) : DbCommandInterceptor
    {
        public bool Triggered { get; private set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains($"INSERT INTO [dbo].[{table}]", StringComparison.Ordinal))
            {
                Triggered = true;
                throw new InvalidOperationException("Simulated purchase persistence failure.");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains($"INSERT INTO [dbo].[{table}]", StringComparison.Ordinal))
            {
                Triggered = true;
                throw new InvalidOperationException("Simulated purchase persistence failure.");
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [PurchasingSqlFact]
    public async Task PurchaseTst05PostsAtomicallyAndIdempotently()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var seedStock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(10m, seedStock.QuantityBase);
        Assert.Equal(400_000m, seedStock.ValueVnd);
        Assert.Equal(500_000m, await db.DebtItems.Where(x => x.PartnerId == fixture.SupplierId && x.Direction == 2).SumAsync(x => x.OutstandingAmount));
        Assert.Equal(1_000_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var draft = await service.CreateAsync(new PurchaseDraftRequest(
            fixture.SupplierId, new DateOnly(2026, 12, 21), null, null,
            null, null, 200_000m, fixture.CashId,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10m, 50_000m)]),
            fixture.ActorId, CancellationToken.None);
        Assert.Equal(500_000m, draft.Total);
        Assert.Equal(0, draft.Status);
        db.ChangeTracker.Clear();
        var key = Guid.NewGuid();
        var request = new PostPurchaseRequest(draft.RowVersion);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(db.Database.GetConnectionString()).Options;
        await using var secondDb = new AppDbContext(options);
        var secondService = new PurchasingService(secondDb, new PostingTransaction(secondDb, TimeProvider.System), TimeProvider.System);
        var concurrent = await Task.WhenAll(
            service.PostAsync(draft.Id, request, fixture.ActorId, key, CancellationToken.None),
            secondService.PostAsync(draft.Id, request, fixture.ActorId, key, CancellationToken.None));
        var posted = concurrent[0];
        Assert.Equal(posted.Id, concurrent[1].Id);
        Assert.Equal(1, posted.Status);
        Assert.Equal(500_000m, posted.Total);
        Assert.Equal(200_000m, posted.PaidAmount);
        Assert.Equal(300_000m, posted.OutstandingAmount);
        db.ChangeTracker.Clear();
        var repeated = await service.PostAsync(draft.Id, request, fixture.ActorId, key, CancellationToken.None);
        Assert.Equal(posted.Id, repeated.Id);
        var changed = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.PostAsync(draft.Id, new PostPurchaseRequest(new byte[8]), fixture.ActorId, key, CancellationToken.None));
        Assert.Equal(409, changed.Status);
        var otherKey = await Assert.ThrowsAsync<OperationFailure>(() =>
            service.PostAsync(draft.Id, request, fixture.ActorId, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(409, otherKey.Status);
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(20m, stock.QuantityBase);
        Assert.Equal(900_000m, stock.ValueVnd);
        Assert.Equal(45_000m, stock.ValueVnd / stock.QuantityBase);
        Assert.Equal(300_000m, (await db.DebtItems.AsNoTracking().SingleAsync(x => x.SourceDocumentId == draft.Id)).OutstandingAmount);
        var debts = await db.DebtItems.AsNoTracking().Where(x => x.PartnerId == fixture.SupplierId && x.Direction == 2).ToListAsync();
        Assert.Equal(800_000m, debts.Sum(x => x.OutstandingAmount));
        var debtIds = debts.Select(x => x.Id).ToArray();
        Assert.Equal(800_000m, await db.DebtMovements.Where(x => debtIds.Contains(x.DebtItemId)).SumAsync(x => x.AmountDelta));
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == draft.Id);
        Assert.Equal(200_000m, payment.Amount);
        Assert.Equal(1, payment.Status);
        Assert.Equal(6, payment.Purpose);
        Assert.Empty(await db.PaymentAllocations.Where(x => x.PaymentId == payment.Id).ToListAsync());
        Assert.Equal(-200_000m, (await db.CashMovements.SingleAsync(x => x.PaymentId == payment.Id)).AmountDelta);
        Assert.Equal(800_000m, await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.AmountDelta));
        Assert.Equal(900_000m, await db.StockMovements.Where(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId).SumAsync(x => x.ValueDelta));
        Assert.Equal(20m, await db.StockMovements.Where(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId).SumAsync(x => x.QuantityDelta));
        Assert.Equal(1, await db.IdempotencyRequests.CountAsync(x => x.Key == key && x.Operation == "purchase-post"));
        Assert.Equal(1, await db.AuditLogs.CountAsync(x => x.EntityId == draft.Id && x.Action == "PurchasePosted"));

        Assert.Equal(800_000m, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        Assert.Equal(1, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId && x.MovementType == 2));
        Assert.Equal(1, await db.Payments.CountAsync(x => x.SourceDocumentId == draft.Id));
        Assert.Equal(50_000m, (await db.Products.AsNoTracking().SingleAsync(x => x.Id == fixture.ProductId)).LastPurchasePrice);
        Assert.Contains(await db.AuditLogs.AsNoTracking().Where(x => x.EntityId == draft.Id).ToListAsync(),
            audit => audit.UserId == fixture.ActorId && audit.CorrelationId != Guid.Empty);
    }

    [PurchasingSqlTheory]
    [InlineData(0, 500000, 1000000)]
    [InlineData(500000, 0, 500000)]
    public async Task PurchaseSupportsCreditAndFullPayment(int paid, int outstanding, int cashAfter)
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var draft = await service.CreateAsync(new PurchaseDraftRequest(
            fixture.SupplierId, new DateOnly(2026, 12, 21), null, null, null, null, paid,
            paid == 0 ? null : fixture.CashId,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10m, 50_000m)]),
            fixture.ActorId, CancellationToken.None);
        db.ChangeTracker.Clear();
        var posted = await service.PostAsync(draft.Id, new PostPurchaseRequest(draft.RowVersion),
            fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(outstanding, posted.OutstandingAmount);
        Assert.Equal(cashAfter, (await db.CashBalances.AsNoTracking().SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        Assert.Equal(outstanding, await db.DebtItems.Where(x => x.SourceDocumentId == draft.Id)
            .SumAsync(x => x.OutstandingAmount));
    }

    [PurchasingSqlFact]
    public async Task DraftRejectsInvalidSupplierProductAndExcessPayment()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var service = new PurchasingService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var valid = new PurchaseDraftRequest(fixture.SupplierId, new DateOnly(2026, 12, 21), null, null,
            null, null, 0, null,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10m, 50_000m)]);
        var cases = new[]
        {
            valid with { PartnerId = long.MaxValue },
            valid with { Lines = [new PurchaseLineRequest(long.MaxValue, fixture.WarehouseId, fixture.UnitId, 1, 1)] },
            valid with { PaidAmount = 500_001m, CashAccountId = fixture.CashId },
            valid with { Lines = [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, -1, 1)] }
        };
        foreach (var invalid in cases)
        {
            var failure = await Assert.ThrowsAsync<OperationFailure>(() =>
                service.CreateAsync(invalid, fixture.ActorId, CancellationToken.None));
            Assert.Equal(422, failure.Status);
            db.ChangeTracker.Clear();
        }
        Assert.Equal(10m, (await db.StockBalances.SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId)).QuantityBase);
        Assert.Equal(1_000_000m, (await db.CashBalances.SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
    }

    [PurchasingSqlFact]
    public async Task PurchaseInvalidatesPreviouslyPreviewedStockAndPayableOpening()
    {
        var fixture = await CreateFixtureAsync();
        await using var db = fixture.Db;
        var store = await db.Stores.SingleAsync();
        var marker = "QA08-" + Guid.NewGuid().ToString("N")[..12];
        var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "QA new stock", CreatedAtUtc = DateTime.UtcNow };
        var supplier = new Partner { StoreId = store.Id, Code = marker, FullName = "QA new supplier", IsSupplier = true, CreatedAtUtc = DateTime.UtcNow };
        db.AddRange(warehouse, supplier);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var opening = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        async Task<OpeningBatchResponse> Preview(OpeningLineRequest line)
        {
            var preview = await opening.PreviewAsync(new OpeningPreviewRequest(new DateOnly(2026, 12, 21), null, [line]),
                fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
            db.ChangeTracker.Clear();
            return Assert.IsType<OpeningBatchResponse>(preview.Batch);
        }
        var stockBatch = await Preview(new(OpeningKind.Stock, ProductId: fixture.ProductId, WarehouseId: warehouse.Id,
            UnitId: fixture.UnitId, QuantityEntered: 1, ValueVnd: 100));
        var apBatch = await Preview(new(OpeningKind.Payable, PartnerId: supplier.Id, ValueVnd: 500));
        using var factory = new PurchaseFactory(db.Database.GetConnectionString()!);
        using var http = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Add("X-Purchase-Qa", "warehouse");
        http.DefaultRequestHeaders.Add("X-Purchase-Actor", fixture.ActorId.ToString());
        using var create = await http.PostAsJsonAsync("/api/v1/documents", new PurchaseDraftRequest(supplier.Id, new DateOnly(2026, 12, 21), null, null, null, null, 100, fixture.CashId,
            [new(fixture.ProductId, warehouse.Id, fixture.UnitId, 2, 100)]));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var draft = Assert.IsType<PurchaseDocumentResponse>(await create.Content.ReadFromJsonAsync<PurchaseDocumentResponse>());
        http.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var post = await http.PostAsJsonAsync($"/api/v1/documents/{draft.Id}/post", new PostPurchaseRequest(draft.RowVersion));
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        foreach (var batch in new[] { stockBatch, apBatch })
        {
            var denied = await Assert.ThrowsAsync<OperationFailure>(() => opening.PostAsync(batch.Id, new OpeningPostRequest(batch.RowVersion), fixture.ActorId, Guid.NewGuid(), CancellationToken.None));
            Assert.Equal(409, denied.Status);
            Assert.Equal("opening_preview_stale", denied.Code);
            db.ChangeTracker.Clear();
            Assert.Equal(0, (await db.OpeningBatches.AsNoTracking().SingleAsync(x => x.Id == batch.Id)).Status);
        }
        // The account was funded by opening first. A new cash opening cannot be previewed
        // after it has been used; a purchase alone cannot fund an untouched cash account.
        var cashPreview = await opening.PreviewAsync(new OpeningPreviewRequest(new DateOnly(2026, 12, 21), null,
            [new(OpeningKind.Cash, CashAccountId: fixture.CashId, ValueVnd: 100)]), fixture.ActorId, Guid.NewGuid(), CancellationToken.None);
        Assert.Null(cashPreview.Batch);
        Assert.Contains(Assert.Single(cashPreview.Lines).Errors, x => x.Code == "opening_cash_already_in_use");
        var stock = await db.StockBalances.SingleAsync(x => x.ProductId == fixture.ProductId && x.WarehouseId == warehouse.Id);
        Assert.Equal(2m, stock.QuantityBase);
        Assert.Equal(200m, stock.ValueVnd);
        Assert.Equal(200m, await db.StockMovements.Where(x => x.ProductId == fixture.ProductId && x.WarehouseId == warehouse.Id).SumAsync(x => x.ValueDelta));
        Assert.Equal(100m, await db.DebtItems.Where(x => x.PartnerId == supplier.Id).SumAsync(x => x.OutstandingAmount));
        Assert.Equal(999_900m, (await db.CashBalances.SingleAsync(x => x.CashAccountId == fixture.CashId)).BalanceVnd);
        Assert.Equal(999_900m, await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.AmountDelta));
    }

    private static async Task<(AppDbContext Db, long ActorId, long WarehouseId, long ProductId, long UnitId, long SupplierId, long CashId)> CreateFixtureAsync()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(PurchasingSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.True(builder.InitialCatalog.StartsWith("SalesManagement_T04_T07_", StringComparison.Ordinal)
            || builder.InitialCatalog.StartsWith("SalesManagement_T04_T08_", StringComparison.Ordinal));
        Assert.Empty(builder.AttachDBFilename);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options;
        var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
        var store = await db.Stores.SingleAsync();
        var actor = await db.Users.SingleAsync(x => x.UsernameNormalized == "T04-FIXTURE-ADMIN");
        var unit = await db.Units.AsNoTracking().FirstAsync(x => x.IsActive);
        var marker = "QA08-" + Guid.NewGuid().ToString("N")[..12];
        var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "Kho QA T08", CreatedAtUtc = DateTime.UtcNow };
        var product = new Product { StoreId = store.Id, Code = marker, Name = "SP01 thử", BaseUnitId = unit.Id, CreatedAtUtc = DateTime.UtcNow };
        var supplier = new Partner { StoreId = store.Id, Code = marker, FullName = "Nhà cung cấp thử", IsSupplier = true, CreatedAtUtc = DateTime.UtcNow };
        var cash = new CashAccount { StoreId = store.Id, Code = marker, Name = "Quỹ QA T08", Method = 1, CreatedAtUtc = DateTime.UtcNow };
        db.AddRange(warehouse, product, supplier, cash);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
        var input = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), "Dữ liệu QA",
        [
            new(OpeningKind.Stock, ProductId: product.Id, WarehouseId: warehouse.Id, UnitId: unit.Id, QuantityEntered: 10m, ValueVnd: 400_000m),
            new(OpeningKind.Cash, CashAccountId: cash.Id, ValueVnd: 1_000_000m),
            new(OpeningKind.Payable, PartnerId: supplier.Id, ValueVnd: 500_000m)
        ]);
        var preview = await service.PreviewAsync(input, actor.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.All(preview.Lines, line => Assert.Empty(line.Errors));
        var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
        db.ChangeTracker.Clear();
        await service.PostAsync(batch.Id, new OpeningPostRequest(batch.RowVersion), actor.Id, Guid.NewGuid(), CancellationToken.None);
        db.ChangeTracker.Clear();
        return (db, actor.Id, warehouse.Id, product.Id, unit.Id, supplier.Id, cash.Id);
    }
}

internal sealed class PurchasingSqlFactAttribute : FactAttribute
{
    public const string Variable = "SALESMANAGEMENT_PURCHASING_TEST_SQL_CONNECTION";
    public PurchasingSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to use the dedicated SQL fixture.";
    }
}

internal sealed class PurchasingSqlTheoryAttribute : TheoryAttribute
{
    public PurchasingSqlTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PurchasingSqlFactAttribute.Variable)))
            Skip = $"Set {PurchasingSqlFactAttribute.Variable} to use the dedicated SQL fixture.";
    }
}
