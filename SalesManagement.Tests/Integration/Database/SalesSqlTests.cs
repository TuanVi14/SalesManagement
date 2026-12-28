using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using SalesManagement.Api.Opening;
using SalesManagement.Api.Selling;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Contracts.Opening;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Contracts.Selling;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Database;

[Collection("Shared T07/T08 posting SQL fixture")]
public sealed class SalesSqlTests
{
    private static readonly DateOnly OpenDate = new(2026, 12, 20);
    private static readonly DateOnly SaleDate = OpenDate.AddDays(1);
    private static readonly CancellationToken Ct = CancellationToken.None;

    [SalesSqlFact]
    public async Task Tst06PostsSaleAndReconcilesStockReceivableAndCash()
    {
        await using var fixture = await CreateFixtureAsync(20m, 900_000m);
        var draft = await DraftAsync(fixture, 4m, 60_000m, 180_000m);
        var posted = await PostAsync(fixture, draft);
        var db = fixture.Db;
        Assert.Equal(240_000m, posted.Total);
        Assert.Equal(60_000m, posted.OutstandingAmount);
        Assert.StartsWith("BH-2026-", posted.Number);
        Assert.StartsWith("PT-2026-", posted.PaymentNumber);
        var detail = await db.DocumentLines.AsNoTracking().SingleAsync(x => x.DocumentId == draft.Id);
        Assert.Equal(180_000m, detail.CostAmount);
        Assert.Equal(60_000m, posted.Total - detail.CostAmount);
        await AssertStockAsync(fixture, 16m, 720_000m);
        var debt = await db.DebtItems.AsNoTracking().SingleAsync(x => x.SourceDocumentId == draft.Id);
        Assert.Equal(1, debt.Direction);
        Assert.Equal(60_000m, debt.OutstandingAmount);
        Assert.Equal(60_000m, (await db.DebtMovements.SingleAsync(x => x.SourceDocumentId == draft.Id)).AmountDelta);
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == draft.Id);
        Assert.Equal(180_000m, payment.Amount);
        Assert.Equal(1, payment.Status);
        Assert.Equal(180_000m, (await db.CashMovements.SingleAsync(x => x.PaymentId == payment.Id)).AmountDelta);
        Assert.Empty(await db.PaymentAllocations.Where(x => x.PaymentId == payment.Id).ToListAsync());
        await AssertCashAsync(fixture, 180_000m);
    }

    [SalesSqlFact]
    public async Task Tst07RoundsMidpointAndAllocatesOneDongWithPromotionStockCost()
    {
        await using var fixture = await CreateFixtureAsync(10m, 500m);
        var request = Input(fixture, 1m, 100.5m) with
        {
            DiscountAmount = 1m,
            Lines = [Line(fixture, 1m, 100.5m), Line(fixture, 1m, 100.5m), Line(fixture, 1m, 0m, promotion: true)]
        };
        var draft = await CreateAsync(fixture, request);
        Assert.Equal(202m, draft.Subtotal);
        Assert.Equal(201m, draft.Total);
        Assert.Equal(new[] { 1m, 0m, 0m }, draft.Lines.OrderBy(x => x.LineNo).Select(x => x.AllocatedDiscount));
        var posted = await PostAsync(fixture, draft);
        var costs = await fixture.Db.DocumentLines.AsNoTracking().Where(x => x.DocumentId == posted.Id)
            .OrderBy(x => x.LineNo).Select(x => x.CostAmount).ToListAsync();
        Assert.Equal(new decimal?[] { 50m, 50m, 50m }, costs);
        await AssertStockAsync(fixture, 7m, 350m);
        var percentage = await CreateAsync(fixture, request with
        {
            DiscountAmount = null, DiscountPercent = 10m,
            Lines = [Line(fixture, 1m, 100_000m), Line(fixture, 1m, 200_000m)]
        });
        Assert.Equal(new[] { 90_000m, 180_000m }, percentage.Lines.OrderBy(x => x.LineNo).Select(x => x.NetAmount));
    }

    [SalesSqlFact]
    public async Task Tst08ConcurrentSevenAndFiveFromTenRejectsLoserAtomically()
    {
        await using var fixture = await CreateFixtureAsync(10m, 1_000m);
        var first = await DraftAsync(fixture, 7m, 100m, 100m);
        var second = await DraftAsync(fixture, 5m, 100m, 100m);
        var result = await PostConcurrentlyAsync(fixture, first, Guid.NewGuid(), second, Guid.NewGuid());
        var winner = Assert.Single(result, x => x.Result is not null).Result!;
        Assert.Equal(409, Assert.Single(result, x => x.Error is not null).Error!.Status);
        var loser = winner.Id == first.Id ? second : first;
        var remaining = winner.Id == first.Id ? 3m : 5m;
        await AssertStockAsync(fixture, remaining, remaining * 100m);
        var db = fixture.Db;
        Assert.Equal(0, (await db.Documents.AsNoTracking().SingleAsync(x => x.Id == loser.Id)).Status);
        Assert.False(await db.DebtItems.AnyAsync(x => x.SourceDocumentId == loser.Id));
        var loserLines = loser.Lines.Select(x => x.Id).ToArray();
        Assert.False(await db.StockMovements.AnyAsync(x => x.DocumentLineId != null && loserLines.Contains(x.DocumentLineId.Value)));
        Assert.False(await db.Payments.AnyAsync(x => x.SourceDocumentId == loser.Id && x.Status != 0));
        Assert.False(await db.CashMovements.AnyAsync(move => db.Payments.Any(x => x.Id == move.PaymentId && x.SourceDocumentId == loser.Id)));
        Assert.Equal(winner.Total - 100m, (await db.DebtItems.SingleAsync(x => x.SourceDocumentId == winner.Id)).OutstandingAmount);
        await AssertCashAsync(fixture, 100m);
    }

    [SalesSqlFact]
    public async Task Tst09SameKeyConcurrentReplayKeepsSingleEffectAndRejectsChangedPayload()
    {
        await using var fixture = await CreateFixtureAsync(10m, 500m);
        var draft = await DraftAsync(fixture, 2m, 100m, 120m);
        var key = Guid.NewGuid();
        var result = await PostConcurrentlyAsync(fixture, draft, key, draft, key);
        Assert.All(result, item =>
        {
            Assert.Null(item.Error);
            Assert.Equal(draft.Id, item.Result!.Id);
            Assert.Equal(1, item.Result.Status);
        });
        Assert.Equal(result[0].Result!.Number, result[1].Result!.Number);
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() =>
            Service(fixture.Db).PostAsync(draft.Id, new PostSaleRequest(new byte[8]), fixture.Actor.Id, key, Ct))).Status);
        Assert.Equal(1, await fixture.Db.IdempotencyRequests.CountAsync(x => x.Key == key));
        Assert.Equal(1, await fixture.Db.Payments.CountAsync(x => x.SourceDocumentId == draft.Id && x.Status == 1));
        await AssertStockAsync(fixture, 8m, 400m);
        await AssertCashAsync(fixture, 120m);
    }

    [SalesSqlTheory]
    [InlineData("DebtItems")]
    [InlineData("CashMovements")]
    [InlineData("IdempotencyRequests")]
    public async Task Tst10InjectedPersistenceFaultRollsBackCountersAndAllowsRetry(string table)
    {
        await using var fixture = await CreateFixtureAsync(10m, 1_000m);
        var db = fixture.Db;
        var draft = await DraftAsync(fixture, 2m, 200m, 100m);
        var before = await ReadCountersAsync(fixture);
        var key = Guid.NewGuid();
        var fault = new FailInsert(table);
        await using (var failureDb = new AppDbContext(CreateOptions(fixture.Connection, fault)))
        {
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                Service(failureDb).PostAsync(draft.Id, new PostSaleRequest(draft.RowVersion), fixture.Actor.Id, key, Ct));
        }
        Assert.True(fault.Triggered);
        Assert.Equal(before, await ReadCountersAsync(fixture));
        await AssertStockAsync(fixture, 10m, 1_000m);
        await AssertCashAsync(fixture, 0m);
        var original = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == draft.Id);
        Assert.Equal(0, original.Status);
        Assert.Null(original.Number);
        Assert.False(await db.DocumentLines.AnyAsync(x => x.DocumentId == draft.Id && x.CostAmount != null));
        Assert.False(await db.DebtItems.AnyAsync(x => x.SourceDocumentId == draft.Id));
        Assert.False(await db.DebtMovements.AnyAsync(x => x.SourceDocumentId == draft.Id));
        Assert.False(await db.Payments.AnyAsync(x => x.SourceDocumentId == draft.Id && (x.Status != 0 || x.Number != null)));
        Assert.False(await db.IdempotencyRequests.AnyAsync(x => x.Key == key));
        Assert.False(await db.AuditLogs.AnyAsync(x => x.EntityId == draft.Id && x.Action == "SalePosted"));
        var retry = await PostAsync(fixture, draft, key);
        var nextSale = before.SingleOrDefault(x => x.DocType == 1 && x.BusinessYear == 2026).Next;
        var nextReceipt = before.SingleOrDefault(x => x.DocType == 5 && x.BusinessYear == 2026).Next;
        Assert.Equal(FormattableString.Invariant($"BH-2026-{Math.Max(1, nextSale):D6}"), retry.Number);
        Assert.Equal(FormattableString.Invariant($"PT-2026-{Math.Max(1, nextReceipt):D6}"), retry.PaymentNumber);
        await AssertStockAsync(fixture, 8m, 800m);
        await AssertCashAsync(fixture, 100m);
    }

    [SalesSqlFact]
    public async Task Tst10RejectsBackdateAndInvalidRetailOrExcessPayment()
    {
        await using var fixture = await CreateFixtureAsync(10m, 500m);
        var input = Input(fixture, 1m, 100m);
        var invalid = new[]
        {
            input with { PartnerId = null, PaidAmount = 99m, CashAccountId = fixture.CashId },
            input with { PaidAmount = 101m, CashAccountId = fixture.CashId },
            input with { Lines = [Line(fixture, 0.0000001m, 100m)] },
            input with { Lines = [Line(fixture, 1m, decimal.MaxValue)] }
        };
        foreach (var request in invalid)
        {
            Assert.Equal(422, (await Assert.ThrowsAsync<OperationFailure>(() => CreateAsync(fixture, request))).Status);
            fixture.Db.ChangeTracker.Clear();
        }
        var backdated = await CreateAsync(fixture, input with { BusinessDate = OpenDate.AddDays(-1) });
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() => PostAsync(fixture, backdated))).Status);
        await AssertStockAsync(fixture, 10m, 500m);
        var retail = await CreateAsync(fixture, input with { PartnerId = null, PaidAmount = 100m, CashAccountId = fixture.CashId });
        var posted = await PostAsync(fixture, retail);
        Assert.Equal(0m, posted.OutstandingAmount);
        Assert.False(await fixture.Db.DebtItems.AnyAsync(x => x.SourceDocumentId == posted.Id));
        await AssertCashAsync(fixture, 100m);
    }

    [SalesSqlFact]
    public async Task Tst27AggregatesMixedUnitsAndZeroesExactDepletionWithFullDiscount()
    {
        await using var fixture = await CreateFixtureAsync(5m, 11m);
        var cartonId = await AddPackUnitAsync(fixture, 2m);
        var input = Input(fixture, 1m, 10m) with
        {
            DiscountPercent = 100m,
            Lines = [new SaleLineRequest(fixture.ProductId, fixture.WarehouseId, cartonId, 2m, 10m), Line(fixture, 2m, 4m)]
        };
        var excess = await CreateAsync(fixture, input);
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() => PostAsync(fixture, excess))).Status);
        await AssertStockAsync(fixture, 5m, 11m);
        var exact = await CreateAsync(fixture, input with { Lines = [input.Lines[0], Line(fixture, 1m, 4m)] });
        var posted = await PostAsync(fixture, exact);
        Assert.Equal(0m, posted.Total);
        Assert.Equal(new[] { 4m, 1m }, posted.Lines.OrderBy(x => x.LineNo).Select(x => x.QuantityBase));
        var costs = await fixture.Db.DocumentLines.AsNoTracking().Where(x => x.DocumentId == posted.Id)
            .OrderBy(x => x.LineNo).Select(x => x.CostAmount).ToListAsync();
        Assert.Equal(new decimal?[] { 9m, 2m }, costs);
        await AssertStockAsync(fixture, 0m, 0m);
        Assert.False(await fixture.Db.Payments.AnyAsync(x => x.SourceDocumentId == posted.Id));
        Assert.False(await fixture.Db.DebtItems.AnyAsync(x => x.SourceDocumentId == posted.Id));
    }

    [SalesSqlFact]
    public async Task Tst28RejectsStaleDraftEditsAndWritesAfterPosting()
    {
        await using var fixture = await CreateFixtureAsync(10m, 500m);
        var draft = await DraftAsync(fixture, 2m, 100m);
        var editor = await CreateActorAsync(fixture.Db, "Cashier");
        await using var editorDb = new AppDbContext(CreateOptions(fixture.Connection));
        await using var otherDb = new AppDbContext(CreateOptions(fixture.Connection));
        var other = Service(otherDb);
        var edit = Input(fixture, 3m, 110m) with { ExpectedVersion = draft.RowVersion };
        var changed = await Service(editorDb).UpdateAsync(draft.Id, edit, editor.Id, Ct);
        Assert.Equal(330m, changed.Total);
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() => other.UpdateAsync(draft.Id, edit, fixture.Actor.Id, Ct))).Status);
        otherDb.ChangeTracker.Clear();
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() =>
            other.PostAsync(draft.Id, new PostSaleRequest(draft.RowVersion), fixture.Actor.Id, Guid.NewGuid(), Ct))).Status);
        var posted = await PostAsync(fixture, changed);
        otherDb.ChangeTracker.Clear();
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() =>
            other.UpdateAsync(draft.Id, edit with { ExpectedVersion = posted.RowVersion }, fixture.Actor.Id, Ct))).Status);
        otherDb.ChangeTracker.Clear();
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationFailure>(() =>
            other.PostAsync(draft.Id, new PostSaleRequest(posted.RowVersion), fixture.Actor.Id, Guid.NewGuid(), Ct))).Status);
        await AssertStockAsync(fixture, 7m, 350m);
    }

    [SalesSqlFact]
    public async Task JwtEnforcesPermissionCostVisibilityAndLostResponseReplay()
    {
        await using var fixture = await CreateFixtureAsync(4m, 400m);
        var db = fixture.Db;
        var admin = await CreateActorAsync(db, "Admin");
        var warehouse = await CreateActorAsync(db, "Warehouse");
        using var factory = new SalesFactory(fixture.Connection);
        using var cashier = CreateClient(factory);
        using var denied = CreateClient(factory);
        using var privileged = CreateClient(factory);
        const string list = "/api/v1/documents?docType=sale";
        var debtUri = $"/api/v1/documents/sale-customer-debt?partnerId={fixture.CustomerId}";
        using var anonymous = await cashier.GetAsync(list);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var anonymousDebt = await cashier.GetAsync(debtUri);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousDebt.StatusCode);
        await SignInAsync(cashier, fixture.Actor);
        await SignInAsync(denied, warehouse);
        await SignInAsync(privileged, admin);
        using var deniedList = await denied.GetAsync(list);
        Assert.Equal(HttpStatusCode.Forbidden, deniedList.StatusCode);
        using var deniedDebt = await denied.GetAsync(debtUri);
        Assert.Equal(HttpStatusCode.Forbidden, deniedDebt.StatusCode);
        using var invalidCustomerDebt = await cashier.GetAsync("/api/v1/documents/sale-customer-debt?partnerId=0");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidCustomerDebt.StatusCode);
        var debtBefore = Assert.IsType<SaleCustomerDebtResponse>(await cashier.GetFromJsonAsync<SaleCustomerDebtResponse>(debtUri));
        Assert.Equal(fixture.CustomerId, debtBefore.PartnerId);
        Assert.Equal(0m, debtBefore.OutstandingAmount);
        var availability = $"/api/v1/stock/availability?warehouseId={fixture.WarehouseId}&productId={fixture.ProductId}";
        using var stock = await cashier.GetAsync(availability);
        Assert.Equal(HttpStatusCode.OK, stock.StatusCode);
        using var stockBody = JsonDocument.Parse(await stock.Content.ReadAsStringAsync());
        Assert.Equal(4m, stockBody.RootElement.GetProperty("quantityBase").GetDecimal());
        Assert.DoesNotContain(stockBody.RootElement.EnumerateObject(), field => field.Name.Contains("cost", StringComparison.OrdinalIgnoreCase));
        using var deniedStock = await denied.GetAsync(availability);
        Assert.Equal(HttpStatusCode.Forbidden, deniedStock.StatusCode);
        using var create = await cashier.PostAsJsonAsync("/api/v1/documents",
            Input(fixture, 2m, 200m, 250m) with { DocType = "sale" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var draft = Assert.IsType<SaleDocumentResponse>(await create.Content.ReadFromJsonAsync<SaleDocumentResponse>());
        var uri = $"/api/v1/documents/{draft.Id}";
        var draftDebt = Assert.IsType<SaleCustomerDebtResponse>(await cashier.GetFromJsonAsync<SaleCustomerDebtResponse>(debtUri));
        Assert.Equal(debtBefore.OutstandingAmount, draftDebt.OutstandingAmount);
        using var deniedById = await denied.GetAsync(uri);
        Assert.Equal(HttpStatusCode.Forbidden, deniedById.StatusCode);
        var key = Guid.NewGuid();
        using var lost = new HttpClient(new LoseResponse(factory.Server.CreateHandler())) { BaseAddress = cashier.BaseAddress };
        lost.DefaultRequestHeaders.Authorization = cashier.DefaultRequestHeaders.Authorization;
        cashier.DefaultRequestHeaders.Add("Idempotency-Key", key.ToString("D"));
        lost.DefaultRequestHeaders.Add("Idempotency-Key", key.ToString("D"));
        var payload = new PostSaleRequest(draft.RowVersion);
        await Assert.ThrowsAsync<HttpRequestException>(() => lost.PostAsJsonAsync(uri + "/post", payload));
        using var retry = await cashier.PostAsJsonAsync(uri + "/post", payload);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var replay = Assert.IsType<SaleDocumentResponse>(await retry.Content.ReadFromJsonAsync<SaleDocumentResponse>());
        Assert.Equal(draft.Id, replay.Id);
        Assert.Equal(1, replay.Status);
        var debtAfter = Assert.IsType<SaleCustomerDebtResponse>(await cashier.GetFromJsonAsync<SaleCustomerDebtResponse>(debtUri));
        Assert.Equal(150m, debtAfter.OutstandingAmount);
        Assert.True(debtAfter.AsOfUtc >= debtBefore.AsOfUtc);
        Assert.All(replay.Lines, x =>
        {
            Assert.Null(x.CostAmount);
            Assert.Null(x.CostUnitSnapshot);
        });
        using var cashierRead = await cashier.GetAsync(uri);
        Assert.Equal(HttpStatusCode.OK, cashierRead.StatusCode);
        var publicJson = await cashierRead.Content.ReadAsStringAsync();
        Assert.DoesNotContain("costAmount", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("costUnitSnapshot", publicJson, StringComparison.OrdinalIgnoreCase);
        var publicResult = Assert.IsType<SaleDocumentResponse>(JsonSerializer.Deserialize<SaleDocumentResponse>(publicJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.All(publicResult.Lines, x =>
        {
            Assert.Null(x.CostAmount);
            Assert.Null(x.CostUnitSnapshot);
        });
        using var adminRead = await privileged.GetAsync(uri);
        Assert.Equal(HttpStatusCode.OK, adminRead.StatusCode);
        var internalResult = Assert.IsType<SaleDocumentResponse>(await adminRead.Content.ReadFromJsonAsync<SaleDocumentResponse>());
        Assert.Equal(200m, Assert.Single(internalResult.Lines).CostAmount);
        var escaped = Uri.EscapeDataString(replay.Number!);
        using var found = await cashier.GetAsync(list + "&search=" + escaped);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        using var listBody = JsonDocument.Parse(await found.Content.ReadAsStringAsync());
        var item = Assert.Single(listBody.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(replay.Id, item.GetProperty("id").GetInt64());
        Assert.Equal(fixture.Actor.Id, (await db.Documents.AsNoTracking().SingleAsync(x => x.Id == draft.Id)).PostedBy);
        var audit = Assert.Single(await db.AuditLogs.AsNoTracking().Where(x => x.EntityId == draft.Id && x.Action == "SalePosted").ToListAsync());
        Assert.Equal(fixture.Actor.Id, audit.UserId);
        Assert.NotEqual(Guid.Empty, audit.CorrelationId);
        Assert.Equal(1, await db.IdempotencyRequests.CountAsync(x => x.Key == key));
        await AssertStockAsync(fixture, 2m, 200m);
        await AssertCashAsync(fixture, 250m);
    }

    [SalesSqlFact]
    public async Task T07bSaleInvalidatesPreviouslyPreviewedReceivableAndCashOpening()
    {
        await using var fixture = await CreateFixtureAsync(10m, 500m);
        var db = fixture.Db;
        using var factory = new SalesFactory(fixture.Connection);
        using var client = CreateClient(factory);
        await SignInAsync(client, await CreateActorAsync(db, "Admin"));
        async Task<OpeningBatchResponse> PreviewAsync(OpeningLineRequest line)
        {
            using var reply = await client.PostAsJsonAsync("/api/v1/opening-batches", new OpeningPreviewRequest(OpenDate, null, [line]));
            Assert.Equal(HttpStatusCode.Created, reply.StatusCode);
            var preview = Assert.IsType<OpeningPreviewResponse>(await reply.Content.ReadFromJsonAsync<OpeningPreviewResponse>());
            Assert.All(preview.Lines, x => Assert.Empty(x.Errors));
            return Assert.IsType<OpeningBatchResponse>(preview.Batch);
        }

        var receivable = await PreviewAsync(new(OpeningKind.Receivable, PartnerId: fixture.CustomerId, ValueVnd: 100m));
        var cash = await PreviewAsync(new(OpeningKind.Cash, CashAccountId: fixture.CashId, ValueVnd: 100m));
        using var saleDraft = await client.PostAsJsonAsync("/api/v1/documents", Input(fixture, 4m, 100m, 150m));
        Assert.Equal(HttpStatusCode.Created, saleDraft.StatusCode);
        var sale = Assert.IsType<SaleDocumentResponse>(await saleDraft.Content.ReadFromJsonAsync<SaleDocumentResponse>());
        using var posted = await PostWithKeyAsync(client, $"/api/v1/documents/{sale.Id}/post", new PostSaleRequest(sale.RowVersion));
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        foreach (var openingBatch in new[] { receivable, cash })
        {
            using var conflict = await PostWithKeyAsync(client, $"/api/v1/opening-batches/{openingBatch.Id}/post",
                new OpeningPostRequest(openingBatch.RowVersion));
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
            Assert.Equal("opening_preview_stale", problem.RootElement.GetProperty("code").GetString());
            Assert.Equal(0, (await db.OpeningBatches.AsNoTracking().SingleAsync(x => x.Id == openingBatch.Id)).Status);
        }

        await AssertStockAsync(fixture, 6m, 300m);
        await AssertCashAsync(fixture, 150m);
        var debt = await db.DebtItems.SingleAsync(x => x.PartnerId == fixture.CustomerId);
        Assert.Equal(250m, debt.OutstandingAmount);
        Assert.Equal(250m, await db.DebtMovements.Where(x => x.DebtItemId == debt.Id).SumAsync(x => x.AmountDelta));
    }

    [SalesSqlFact]
    public async Task T07bOpeningPurchaseAndSaleShareStockWhilePayableAndReceivableStaySeparate()
    {
        await using var fixture = await CreateFixtureAsync(10m, 400_000m, seedStock: false);
        var db = fixture.Db;
        var supplier = new Partner
        {
            StoreId = fixture.StoreId, Code = Marker(), FullName = "NCC tích hợp T09", IsSupplier = true, CreatedAtUtc = DateTime.UtcNow
        };
        db.Add(supplier);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        using var factory = new SalesFactory(fixture.Connection);
        using var client = CreateClient(factory);
        await SignInAsync(client, await CreateActorAsync(db, "Admin"));
        var opening = new OpeningPreviewRequest(OpenDate, null,
            [new(OpeningKind.Stock, ProductId: fixture.ProductId, WarehouseId: fixture.WarehouseId,
                UnitId: fixture.UnitId, QuantityEntered: 10m, ValueVnd: 400_000m)]);
        using var openingReply = await client.PostAsJsonAsync("/api/v1/opening-batches", opening);
        Assert.Equal(HttpStatusCode.Created, openingReply.StatusCode);
        using var openingJson = JsonDocument.Parse(await openingReply.Content.ReadAsStringAsync());
        var openingBatch = openingJson.RootElement.GetProperty("batch");
        var openingId = openingBatch.GetProperty("id").GetInt64();
        var openingVersion = openingBatch.GetProperty("rowVersion").GetBytesFromBase64();
        using var openingPost = await PostWithKeyAsync(client, $"/api/v1/opening-batches/{openingId}/post", new OpeningPostRequest(openingVersion));
        Assert.Equal(HttpStatusCode.OK, openingPost.StatusCode);
        await AssertStockAsync(fixture, 10m, 400_000m);

        using var createPurchase = await client.PostAsJsonAsync("/api/v1/documents", new PurchaseDraftRequest(
            supplier.Id, SaleDate, null, null, null, null, 0m, null,
            [new PurchaseLineRequest(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, 10m, 50_000m)]));
        Assert.Equal(HttpStatusCode.Created, createPurchase.StatusCode);
        var purchaseDraft = Assert.IsType<PurchaseDocumentResponse>(await createPurchase.Content.ReadFromJsonAsync<PurchaseDocumentResponse>());
        using var purchaseReply = await PostWithKeyAsync(client, $"/api/v1/documents/{purchaseDraft.Id}/post",
            new PostPurchaseRequest(purchaseDraft.RowVersion));
        Assert.Equal(HttpStatusCode.OK, purchaseReply.StatusCode);
        var purchase = Assert.IsType<PurchaseDocumentResponse>(await purchaseReply.Content.ReadFromJsonAsync<PurchaseDocumentResponse>());
        Assert.Equal(1, purchase.Status);
        await AssertStockAsync(fixture, 20m, 900_000m);

        using var createSale = await client.PostAsJsonAsync("/api/v1/documents", Input(fixture, 4m, 60_000m, 180_000m));
        Assert.Equal(HttpStatusCode.Created, createSale.StatusCode);
        var saleDraft = Assert.IsType<SaleDocumentResponse>(await createSale.Content.ReadFromJsonAsync<SaleDocumentResponse>());
        using var saleReply = await PostWithKeyAsync(client, $"/api/v1/documents/{saleDraft.Id}/post", new PostSaleRequest(saleDraft.RowVersion));
        Assert.Equal(HttpStatusCode.OK, saleReply.StatusCode);
        var sale = Assert.IsType<SaleDocumentResponse>(await saleReply.Content.ReadFromJsonAsync<SaleDocumentResponse>());
        Assert.Equal(240_000m, sale.Total);
        Assert.Equal(180_000m, (await db.DocumentLines.SingleAsync(x => x.DocumentId == sale.Id)).CostAmount);
        await AssertStockAsync(fixture, 16m, 720_000m);
        await AssertCashAsync(fixture, 180_000m);
        var payable = await db.DebtItems.SingleAsync(x => x.SourceDocumentId == purchase.Id);
        var receivable = await db.DebtItems.SingleAsync(x => x.SourceDocumentId == sale.Id);
        Assert.Equal(2, payable.Direction);
        Assert.Equal(supplier.Id, payable.PartnerId);
        Assert.Equal(500_000m, payable.OutstandingAmount);
        Assert.Equal(500_000m, await db.DebtMovements.Where(x => x.DebtItemId == payable.Id).SumAsync(x => x.AmountDelta));
        Assert.Equal(1, receivable.Direction);
        Assert.Equal(fixture.CustomerId, receivable.PartnerId);
        Assert.Equal(60_000m, receivable.OutstandingAmount);
        Assert.Equal(60_000m, await db.DebtMovements.Where(x => x.DebtItemId == receivable.Id).SumAsync(x => x.AmountDelta));
    }

    private static SalesService Service(AppDbContext db) => new(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);

    private static SaleLineRequest Line(Fixture fixture, decimal quantity, decimal price, bool promotion = false) =>
        new(fixture.ProductId, fixture.WarehouseId, fixture.UnitId, quantity, price, promotion);

    private static SaleDraftRequest Input(Fixture fixture, decimal quantity, decimal price, decimal paid = 0m) =>
        new(fixture.CustomerId, SaleDate, null, null, null, null, paid, paid == 0m ? null : fixture.CashId,
            [Line(fixture, quantity, price)], DocType: "sale");

    private static Task<SaleDocumentResponse> DraftAsync(Fixture fixture, decimal quantity, decimal price, decimal paid = 0m) =>
        CreateAsync(fixture, Input(fixture, quantity, price, paid));

    private static async Task<SaleDocumentResponse> CreateAsync(Fixture fixture, SaleDraftRequest request)
    {
        fixture.Db.ChangeTracker.Clear();
        return await Service(fixture.Db).CreateAsync(request, fixture.Actor.Id, Ct);
    }

    private static async Task<SaleDocumentResponse> PostAsync(Fixture fixture, SaleDocumentResponse request, Guid? key = null)
    {
        fixture.Db.ChangeTracker.Clear();
        return await Service(fixture.Db).PostAsync(request.Id, new PostSaleRequest(request.RowVersion), fixture.Actor.Id, key ?? Guid.NewGuid(), Ct);
    }

    private static async Task<(SaleDocumentResponse? Result, OperationFailure? Error)[]> PostConcurrentlyAsync(
        Fixture fixture, SaleDocumentResponse first, Guid firstKey, SaleDocumentResponse second, Guid secondKey)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrivals = 0;
        async Task<(SaleDocumentResponse?, OperationFailure?)> AttemptAsync(SaleDocumentResponse draft, Guid key)
        {
            await using var db = new AppDbContext(CreateOptions(fixture.Connection));
            if (Interlocked.Increment(ref arrivals) == 2)
                ready.SetResult();
            await go.Task.WaitAsync(TimeSpan.FromSeconds(10));
            try { return (await Service(db).PostAsync(draft.Id, new PostSaleRequest(draft.RowVersion), fixture.Actor.Id, key, Ct), null); }
            catch (OperationFailure failure) { return (null, failure); }
        }
        var firstAttempt = AttemptAsync(first, firstKey);
        var secondAttempt = AttemptAsync(second, secondKey);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
        go.SetResult();
        return await Task.WhenAll(firstAttempt, secondAttempt);
    }

    private static async Task AssertStockAsync(Fixture fixture, decimal quantity, decimal value)
    {
        var db = fixture.Db;
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x =>
            x.WarehouseId == fixture.WarehouseId && x.ProductId == fixture.ProductId);
        var ledger = await db.StockMovements.AsNoTracking().Where(x =>
            x.WarehouseId == fixture.WarehouseId && x.ProductId == fixture.ProductId).ToListAsync();
        Assert.Equal(quantity, stock.QuantityBase);
        Assert.Equal(value, stock.ValueVnd);
        Assert.Equal(quantity, ledger.Sum(x => x.QuantityDelta));
        Assert.Equal(value, ledger.Sum(x => x.ValueDelta));
    }

    private static async Task AssertCashAsync(Fixture fixture, decimal value)
    {
        var db = fixture.Db;
        Assert.Equal(value, await db.CashBalances.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.BalanceVnd));
        Assert.Equal(value, await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.AmountDelta));
    }

    private static async Task<(short DocType, short BusinessYear, long Next)[]> ReadCountersAsync(Fixture fixture) =>
        (await fixture.Db.DocumentCounters.AsNoTracking().Where(x => x.StoreId == fixture.StoreId)
            .OrderBy(x => x.DocType).ThenBy(x => x.BusinessYear).ToListAsync())
        .Select(x => (x.DocType, x.BusinessYear, x.NextNumber)).ToArray();

    private static async Task<long> AddPackUnitAsync(Fixture fixture, decimal factor)
    {
        var db = fixture.Db;
        var unit = new SalesManagement.Core.Domain.Entities.Unit { Code = Marker(), Name = "Thùng QA T09", CreatedAtUtc = DateTime.UtcNow };
        db.Add(unit);
        await db.SaveChangesAsync();
        db.ProductUnits.Add(new ProductUnit
        {
            StoreId = fixture.StoreId, ProductId = fixture.ProductId, UnitId = unit.Id,
            FactorToBase = factor, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return unit.Id;
    }

    private static string Marker() => "QA09-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    private static DbContextOptions<AppDbContext> CreateOptions(string connection, params IInterceptor[] interceptors) =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).AddInterceptors(interceptors).Options;

    private static async Task<Fixture> CreateFixtureAsync(decimal quantity, decimal value, bool seedStock = true)
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(SalesSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T09_", builder.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(builder.AttachDBFilename);
        var db = new AppDbContext(CreateOptions(builder.ConnectionString));
        try
        {
            await db.Database.OpenConnectionAsync();
            Assert.Equal(builder.InitialCatalog, db.Database.GetDbConnection().Database, ignoreCase: true);
            await using (var check = db.Database.GetDbConnection().CreateCommand())
            {
                check.CommandText = "SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP';";
                Assert.Equal("TRUE", Assert.IsType<string>(await check.ExecuteScalarAsync()));
            }
            if (!await db.Stores.AnyAsync())
            {
                Assert.False(await db.Users.AnyAsync());
                using var factory = new SalesFactory(builder.ConnectionString);
                await using var scope = factory.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AdministrationService>().BootstrapAdminAsync(
                    "T04-FIXTURE-ADMIN", "Admin QA T09", "$aZ0!" + Guid.NewGuid().ToString("N"), "Fixture QA T09", Ct);
            }
            var store = await db.Stores.SingleAsync();
            var actor = await CreateActorAsync(db, "Cashier");
            var openingActor = await CreateActorAsync(db, "Admin");
            var unit = await db.Units.AsNoTracking().OrderBy(x => x.Id).FirstAsync(x => x.IsActive);
            var marker = Marker();
            var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "Kho QA T09", CreatedAtUtc = DateTime.UtcNow };
            var product = new Product { StoreId = store.Id, Code = marker, Name = "Hàng QA T09", BaseUnitId = unit.Id, CreatedAtUtc = DateTime.UtcNow };
            var customer = new Partner { StoreId = store.Id, Code = marker, FullName = "Khách QA T09", IsCustomer = true, CreatedAtUtc = DateTime.UtcNow };
            var cash = new CashAccount { StoreId = store.Id, Code = marker, Name = "Quỹ QA T09", Method = 1, CreatedAtUtc = DateTime.UtcNow };
            db.AddRange(warehouse, product, customer, cash);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            if (seedStock)
            {
                var opening = new OpeningService(db, new PostingTransaction(db, TimeProvider.System), TimeProvider.System);
                var preview = await opening.PreviewAsync(new OpeningPreviewRequest(OpenDate, "Tồn đầu QA T09",
                    [new(OpeningKind.Stock, ProductId: product.Id, WarehouseId: warehouse.Id, UnitId: unit.Id,
                        QuantityEntered: quantity, ValueVnd: value)]), openingActor.Id, Guid.NewGuid(), Ct);
                Assert.All(preview.Lines, x => Assert.Empty(x.Errors));
                var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
                db.ChangeTracker.Clear();
                await opening.PostAsync(batch.Id, new OpeningPostRequest(batch.RowVersion), openingActor.Id, Guid.NewGuid(), Ct);
                db.ChangeTracker.Clear();
            }
            return new Fixture(db, builder.ConnectionString, store.Id, actor, warehouse.Id, product.Id, unit.Id, customer.Id, cash.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private static async Task<Actor> CreateActorAsync(AppDbContext db, string role)
    {
        var password = "$aZ0!" + Guid.NewGuid().ToString("N");
        var user = new User
        {
            UsernameNormalized = Marker(), DisplayName = "Người dùng QA T09", MustChangePassword = false, CreatedAtUtc = DateTime.UtcNow
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        db.Add(user);
        await db.SaveChangesAsync();
        var roleId = await db.Roles.Where(x => x.Code == role).Select(x => x.Id).SingleAsync();
        db.Add(new UserRole { UserId = user.Id, RoleId = roleId });
        await db.SaveChangesAsync();
        return new Actor(user.Id, user.UsernameNormalized, password);
    }

    private static HttpClient CreateClient(SalesFactory factory) => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
    });

    private static async Task<HttpResponseMessage> PostWithKeyAsync<T>(HttpClient client, string uri, T payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task SignInAsync(HttpClient client, Actor actor)
    {
        using var reply = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(actor.Username, actor.Password));
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        var session = Assert.IsType<SessionResponse>(await reply.Content.ReadFromJsonAsync<SessionResponse>());
        Assert.False(session.MustChangePassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }

    private sealed record Actor(long Id, string Username, string Password)
    {
        public override string ToString() => nameof(Actor);
    }

    private sealed record Fixture(AppDbContext Db, string Connection, long StoreId, Actor Actor,
        long WarehouseId, long ProductId, long UnitId, long CustomerId, long CashId) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Db.DisposeAsync();
        public override string ToString() => nameof(Fixture);
    }

    private sealed class SalesFactory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging => logging.AddFilter<EventLogLoggerProvider>(_ => false));
            var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:SalesManagement"] = connection, ["Auth:SigningKeyBase64"] = signingKey }));
        }
    }

    private sealed class LoseResponse(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var response = await base.SendAsync(request, cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            throw new HttpRequestException("Simulated response loss after successful sale commit.");
        }
    }

    private sealed class FailInsert(string table) : DbCommandInterceptor
    {
        public bool Triggered { get; private set; }

        private void RejectInsert(DbCommand command)
        {
            if (!command.CommandText.Contains($"INSERT INTO [dbo].[{table}]", StringComparison.Ordinal))
                return;
            Triggered = true;
            throw new InvalidOperationException("Simulated sale persistence failure.");
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            RejectInsert(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            RejectInsert(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}

internal sealed class SalesSqlFactAttribute : FactAttribute
{
    public const string Variable = "SALESMANAGEMENT_SALES_TEST_SQL_CONNECTION";

    public SalesSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to run SQL Server integration tests on a dedicated T09 fixture.";
    }
}

internal sealed class SalesSqlTheoryAttribute : TheoryAttribute
{
    public SalesSqlTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SalesSqlFactAttribute.Variable)))
            Skip = $"Set {SalesSqlFactAttribute.Variable} to run SQL Server integration tests on a dedicated T09 fixture.";
    }
}
