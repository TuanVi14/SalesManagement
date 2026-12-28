using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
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
using SalesManagement.Contracts.Authentication;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Opening;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Contracts.Returning;
using SalesManagement.Contracts.Selling;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;
using CatalogUnit = SalesManagement.Core.Domain.Entities.Unit;

namespace SalesManagement.Tests.Integration.Database;

[Collection("T10 SQL fixture")]
public sealed class ReturnSqlAcceptanceTests
{
    private const string Documents = "/api/v1/documents";
    private const string Returns = Documents + "/returns";
    private static readonly DateOnly OpeningDate = new(2026, 12, 20);
    private static readonly DateOnly SourceDate = OpeningDate.AddDays(1);
    private static readonly DateOnly ReturnDate = SourceDate.AddDays(1);

    [AcceptanceFact]
    public async Task DesktopPreviewUsesServerAmountsWithoutCreatingADraftAndListFiltersAreInclusive()
    {
        await using var fixture = await Fixture.CreateAsync(20, 900_000);
        using var admin = await fixture.LoginAsync("Admin");
        using var cashier = await fixture.LoginAsync("Cashier");
        using var warehouse = await fixture.LoginAsync("Warehouse");
        var sale = await fixture.SellAsync(admin, 4, 60_000, 180_000);
        var route = Returns + "/sale";
        var draftRequest = Draft(sale.Id, sale.Lines[0].Id, 2);
        var counters = await ReadCountersAsync(fixture);
        using var previewAdmin = await SendAsync(admin, $"{route}/preview", draftRequest);
        var preview = await ReadAsync<ReturnPreviewResponse>(previewAdmin);
        Assert.Equal(120_000, preview.Total);
        Assert.Equal(60_000, preview.OriginalOutstandingAmount);
        Assert.Equal(60_000, preview.DebtReduction);
        Assert.Equal(60_000, preview.RefundAmount);
        Assert.Equal(90_000, Assert.Single(preview.Lines).CostAmount);
        using var previewCashier = await SendAsync(cashier, $"{route}/preview", draftRequest);
        await AssertNoCostAsync(previewCashier);
        using var denied = await SendAsync(warehouse, $"{route}/preview", draftRequest);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.False(await fixture.Db.Documents.AnyAsync(x => x.OriginalDocumentId == sale.Id));
        Assert.Equal(counters, await ReadCountersAsync(fixture));

        var draft = await CreateReturnAsync(admin, route, sale.Id, sale.Lines[0].Id, 2);
        Assert.Equal(preview.Total, draft.Total);
        Assert.Equal(preview.RefundAmount, draft.RefundAmount);
        using var drafts = await admin.GetAsync($"{route}?status=0&fromDate=2026-12-22&toDate=2026-12-22&pageSize=200");
        Assert.Contains((await ReadAsync<PagedResult<ReturnSummary>>(drafts)).Items, x => x.Id == draft.Id);
        using var old = await admin.GetAsync($"{route}?status=0&toDate=2026-12-21&pageSize=200");
        Assert.DoesNotContain((await ReadAsync<PagedResult<ReturnSummary>>(old)).Items, x => x.Id == draft.Id);
        using var posted = await admin.GetAsync($"{route}?status=1&fromDate=2026-12-22&pageSize=200");
        Assert.DoesNotContain((await ReadAsync<PagedResult<ReturnSummary>>(posted)).Items, x => x.Id == draft.Id);
        using var invalidRange = await admin.GetAsync($"{route}?fromDate=2026-12-22&toDate=2026-12-21");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidRange.StatusCode);
    }

    [AcceptanceFact]
    public async Task Tst11PostsHistoricalSaleReturnAndReconcilesAllLedgers()
    {
        await using var fixture = await Fixture.CreateAsync(20, 900_000);
        using var client = await fixture.LoginAsync("Admin");
        var original = await fixture.SellAsync(client, 4, 60_000, 180_000);
        var route = Returns + "/sale";
        var draft = await CreateReturnAsync(client, route, original.Id, original.Lines[0].Id, 2);
        var post = new PostReturnRequest(draft.RowVersion, fixture.CashId, 60_000);
        var key = Guid.NewGuid();
        using var response = await SendAsync(client, $"{route}/{draft.Id}/post", post, key);
        var result = await ReadAsync<ReturnDocumentResponse>(response);
        Assert.Equal(120_000, result.Total);
        Assert.Equal(60_000, result.DebtReduction);
        Assert.Equal(60_000, result.RefundAmount);
        Assert.Equal(90_000, Assert.Single(result.Lines).CostAmount);
        Assert.StartsWith("TBH-2026-", result.Number);
        Assert.StartsWith("PC-2026-", result.PaymentNumber);
        await AssertLedgerAsync(fixture, original.Id, result, key, 18, 810_000, 0, 120_000, 90_000, -60_000, 7);
        var profit = await fixture.Db.SalesProfitMovements.SingleAsync(x => x.DocumentId == result.Id);
        Assert.Equal(ReturnDate, profit.BusinessDate);
        Assert.Equal(-120_000, profit.NetRevenue);
        Assert.Equal(-90_000, profit.CostOfGoodsSold);
        var source = await fixture.Db.Documents.AsNoTracking().SingleAsync(x => x.Id == original.Id);
        Assert.Equal(original.RowVersion, source.RowVersion);
        var sourceProfit = await fixture.Db.SalesProfitMovements.SingleAsync(x => x.DocumentId == original.Id);
        Assert.Equal(240_000, sourceProfit.NetRevenue);
        Assert.Equal(180_000, sourceProfit.CostOfGoodsSold);

        using var replay = await SendAsync(client, $"{route}/{draft.Id}/post", post, key);
        Assert.Equal(await response.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var mismatch = await SendAsync(client, $"{route}/{draft.Id}/post", post with { ConfirmedRefundAmount = 1 }, key);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Contains("IDEMPOTENCY_MISMATCH", await mismatch.Content.ReadAsStringAsync());
        using var originalQuantity = await SendAsync(client, route, Draft(original.Id, original.Lines[0].Id, 3));
        Assert.Equal(HttpStatusCode.Conflict, originalQuantity.StatusCode);
        using var exceedsOriginal = await SendAsync(client, route, Draft(original.Id, original.Lines[0].Id, 5));
        Assert.Equal(HttpStatusCode.Conflict, exceedsOriginal.StatusCode);
        using var update = await client.PatchAsJsonAsync($"{route}/{draft.Id}", Draft(original.Id, original.Lines[0].Id, 1) with
        {
            ExpectedVersion = result.RowVersion
        });
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        await AssertLedgerAsync(fixture, original.Id, result, key, 18, 810_000, 0, 120_000, 90_000, -60_000, 7);
    }

    [AcceptanceFact]
    public async Task Tst12PostsPurchaseReturnAtCurrentAverageWithSeparateVariance()
    {
        await using var fixture = await Fixture.CreateAsync(10, 400_000, 1_000_000);
        using var client = await fixture.LoginAsync("Admin");
        var original = await fixture.BuyAsync(client, 10, 50_000, 450_000);
        var route = Returns + "/purchase";
        var draft = await CreateReturnAsync(client, route, original.Id, original.Lines[0].Id, 2);
        var key = Guid.NewGuid();
        using var response = await SendAsync(client, $"{route}/{draft.Id}/post",
            new PostReturnRequest(draft.RowVersion, fixture.CashId, 50_000), key);
        var result = await ReadAsync<ReturnDocumentResponse>(response);
        Assert.Equal(100_000, result.Total);
        Assert.Equal(50_000, result.DebtReduction);
        Assert.Equal(50_000, result.RefundAmount);
        Assert.Equal(90_000, Assert.Single(result.Lines).CostAmount);
        Assert.Equal(10_000, result.PurchaseCostVariance);
        Assert.StartsWith("TMH-2026-", result.Number);
        Assert.StartsWith("PT-2026-", result.PaymentNumber);
        await AssertLedgerAsync(fixture, original.Id, result, key, 18, 810_000, 0, 600_000, -90_000, 50_000, 8);
        Assert.False(await fixture.Db.SalesProfitMovements.AnyAsync(x => x.DocumentId == result.Id));
        Assert.Equal(original.RowVersion, await fixture.Db.Documents.AsNoTracking()
            .Where(x => x.Id == original.Id).Select(x => x.RowVersion).SingleAsync());

        using var excess = await SendAsync(client, route, Draft(original.Id, original.Lines[0].Id, 9));
        Assert.Equal(HttpStatusCode.Conflict, excess.StatusCode);
        using var exceedsOriginal = await SendAsync(client, route, Draft(original.Id, original.Lines[0].Id, 11));
        Assert.Equal(HttpStatusCode.Conflict, exceedsOriginal.StatusCode);
        await fixture.SellAsync(client, 18, 60_000, 0, ReturnDate);
        var noStock = await CreateReturnAsync(client, route, original.Id, original.Lines[0].Id, 1);
        using var rejected = await SendAsync(client, $"{route}/{noStock.Id}/post",
            new PostReturnRequest(noStock.RowVersion, fixture.CashId, 50_000), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Contains("return_stock_insufficient", await rejected.Content.ReadAsStringAsync());
    }

    [AcceptanceFact]
    public async Task MultipleReturnsUseHistoricalPackDiscountPromotionAndRemainder()
    {
        await using var fixture = await Fixture.CreateAsync(12, 120);
        using var client = await fixture.LoginAsync("Admin");
        var original = await fixture.SellPackWithPromotionAsync(client);
        var route = Returns + "/sale";
        var regular = original.Lines[0];
        var promotion = original.Lines[1];
        await fixture.ChangeCatalogAsync(regular.UnitId);

        var amounts = new List<decimal>();
        var discounts = new List<decimal>();
        foreach (var sourceLine in new[] { regular, regular, regular, promotion })
        {
            var draft = await CreateReturnAsync(client, route, original.Id, sourceLine.Id, 1);
            using var posted = await SendAsync(client, $"{route}/{draft.Id}/post", new PostReturnRequest(draft.RowVersion), Guid.NewGuid());
            var result = await ReadAsync<ReturnDocumentResponse>(posted);
            var line = Assert.Single(result.Lines);
            Assert.Equal(3, line.Factor);
            Assert.Equal(3, line.QuantityBase);
            Assert.Equal("Hàng QA T10", line.ProductName);
            Assert.Equal(30, line.CostAmount);
            amounts.Add(line.NetAmount);
            discounts.Add(line.AllocatedDiscount);
        }
        Assert.Equal(new decimal[] { 33, 33, 34, 0 }, amounts);
        Assert.Equal(2, discounts.Sum());
        using var lookup = await client.GetAsync($"{route}/originals/{original.Id}");
        Assert.All((await ReadAsync<ReturnOriginResponse>(lookup)).Lines, line => Assert.Equal(0, line.RemainingBase));
        Assert.Equal(0, await fixture.Db.DebtItems.Where(x => x.SourceDocumentId == original.Id).Select(x => x.OutstandingAmount).SingleAsync());
        Assert.Equal(120, await fixture.Db.StockBalances.Where(x => x.ProductId == fixture.ProductId).Select(x => x.ValueVnd).SingleAsync());
        Assert.Equal(80_000, await fixture.Db.Products.Where(x => x.Id == fixture.ProductId).Select(x => x.LastPurchasePrice).SingleAsync());
    }

    [AcceptanceFact]
    public async Task JwtEnforcesTypePermissionExtraCashRightsStaleVersionAndCostRedaction()
    {
        await using var fixture = await Fixture.CreateAsync(10, 900, 1_000);
        using var admin = await fixture.LoginAsync("Admin");
        using var cashier = await fixture.LoginAsync("Cashier");
        using var warehouse = await fixture.LoginAsync("Warehouse");
        var sale = await fixture.SellAsync(admin, 2, 100, 200);
        var purchase = await fixture.BuyAsync(admin, 2, 100, 200);
        var saleRoute = Returns + "/sale";
        var purchaseRoute = Returns + "/purchase";
        using var forbidden = await warehouse.GetAsync(saleRoute);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var forbiddenPurchase = await cashier.GetAsync(purchaseRoute);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPurchase.StatusCode);
        var unposted = await fixture.NewSaleAsync(admin, 1, 100, 0, SourceDate);
        using var unpostedSource = await SendAsync(admin, saleRoute, Draft(unposted.Id, unposted.Lines[0].Id, 1));
        Assert.Equal(HttpStatusCode.Conflict, unpostedSource.StatusCode);
        Assert.Contains("return_original_not_posted", await unpostedSource.Content.ReadAsStringAsync());
        using var wrongSourceLine = await SendAsync(admin, saleRoute, Draft(sale.Id, unposted.Lines[0].Id, 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongSourceLine.StatusCode);
        var saleDraft = await CreateReturnAsync(cashier, saleRoute, sale.Id, sale.Lines[0].Id, 1);
        var purchaseDraft = await CreateReturnAsync(warehouse, purchaseRoute, purchase.Id, purchase.Lines[0].Id, 1);
        var salePost = new PostReturnRequest(saleDraft.RowVersion, fixture.CashId, 100);
        using var deniedSale = await SendAsync(cashier, $"{saleRoute}/{saleDraft.Id}/post", salePost, Guid.NewGuid());
        using var deniedPurchase = await SendAsync(warehouse, $"{purchaseRoute}/{purchaseDraft.Id}/post",
            new PostReturnRequest(purchaseDraft.RowVersion, fixture.CashId, 100), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, deniedSale.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedPurchase.StatusCode);
        using var edit = await admin.PatchAsJsonAsync($"{saleRoute}/{saleDraft.Id}",
            Draft(sale.Id, sale.Lines[0].Id, 1) with { ExpectedVersion = saleDraft.RowVersion, Note = "new version" });
        var updated = await ReadAsync<ReturnDocumentResponse>(edit);
        using var stale = await SendAsync(admin, $"{saleRoute}/{saleDraft.Id}/post", salePost, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("stale_row_version", await stale.Content.ReadAsStringAsync());
        using var posted = await SendAsync(admin, $"{saleRoute}/{saleDraft.Id}/post", new
        {
            expectedVersion = updated.RowVersion, cashAccountId = fixture.CashId, confirmedRefundAmount = 100, userId = 0
        }, Guid.NewGuid());
        Assert.Equal(90, (await ReadAsync<ReturnDocumentResponse>(posted)).Lines[0].CostAmount);
        var subject = new JwtSecurityTokenHandler().ReadJwtToken(admin.DefaultRequestHeaders.Authorization!.Parameter!).Subject;
        var auditActor = await fixture.Db.AuditLogs.Where(x => x.EntityId == saleDraft.Id && x.Action == "SaleReturnPosted")
            .Select(x => x.UserId).SingleAsync();
        Assert.Equal(long.Parse(subject, System.Globalization.CultureInfo.InvariantCulture), auditActor);
        using var lookup = await cashier.GetAsync($"{saleRoute}/{saleDraft.Id}");
        Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);
        await AssertNoCostAsync(lookup);
        using var adminPurchase = await SendAsync(admin, $"{purchaseRoute}/{purchaseDraft.Id}/post",
            new PostReturnRequest(purchaseDraft.RowVersion, fixture.CashId, 100), Guid.NewGuid());
        Assert.NotNull((await ReadAsync<ReturnDocumentResponse>(adminPurchase)).PurchaseCostVariance);
        using var purchaseLookup = await warehouse.GetAsync($"{purchaseRoute}/{purchaseDraft.Id}");
        Assert.Equal(HttpStatusCode.OK, purchaseLookup.StatusCode);
        await AssertNoCostAsync(purchaseLookup);

        var credit = await fixture.SellAsync(admin, 1, 100, 0, ReturnDate);
        var onlyDebt = await CreateReturnAsync(cashier, saleRoute, credit.Id, credit.Lines[0].Id, 1);
        var key = Guid.NewGuid();
        using var noCash = await SendAsync(cashier, $"{saleRoute}/{onlyDebt.Id}/post", new PostReturnRequest(onlyDebt.RowVersion), key);
        Assert.Equal(100, (await ReadAsync<ReturnDocumentResponse>(noCash)).DebtReduction);
        using var noCashReplay = await SendAsync(cashier, $"{saleRoute}/{onlyDebt.Id}/post", new PostReturnRequest(onlyDebt.RowVersion), key);
        await AssertNoCostAsync(noCashReplay);
        var purchaseCredit = await fixture.NewPurchaseAsync(admin, 1, 100, 0, ReturnDate);
        using var purchasePosted = await SendAsync(admin, $"{Documents}/{purchaseCredit.Id}/post",
            new PostPurchaseRequest(purchaseCredit.RowVersion), Guid.NewGuid());
        var purchaseOnCredit = await ReadAsync<PurchaseDocumentResponse>(purchasePosted);
        var onlyPayable = await CreateReturnAsync(warehouse, purchaseRoute, purchaseOnCredit.Id, purchaseOnCredit.Lines[0].Id, 1);
        using var warehouseReturn = await SendAsync(warehouse, $"{purchaseRoute}/{onlyPayable.Id}/post",
            new PostReturnRequest(onlyPayable.RowVersion), Guid.NewGuid());
        Assert.Equal(100, (await ReadAsync<ReturnDocumentResponse>(warehouseReturn)).DebtReduction);
        await AssertNoCostAsync(warehouseReturn);
    }

    [AcceptanceFact]
    public async Task ConcurrentReturnsCannotConsumeSameOriginalQuantity()
    {
        await using var fixture = await Fixture.CreateAsync(10, 1_000);
        using var firstClient = await fixture.LoginAsync("Admin");
        using var secondClient = await fixture.LoginAsync("Cashier");
        var invoice = await fixture.SellAsync(firstClient, 3, 100, 0);
        var route = Returns + "/sale";
        var first = await CreateReturnAsync(firstClient, route, invoice.Id, invoice.Lines[0].Id, 2);
        var second = await CreateReturnAsync(secondClient, route, invoice.Id, invoice.Lines[0].Id, 2);
        await AssertSingleConcurrentSuccess(
            () => SendAsync(firstClient, $"{route}/{first.Id}/post", new PostReturnRequest(first.RowVersion), Guid.NewGuid()),
            () => SendAsync(secondClient, $"{route}/{second.Id}/post", new PostReturnRequest(second.RowVersion), Guid.NewGuid()),
            "return_quantity_exceeds_remaining");
        var db = fixture.Db;
        Assert.Equal(9, await db.StockBalances.Where(x => x.ProductId == fixture.ProductId).Select(x => x.QuantityBase).SingleAsync());
        Assert.Equal(100, await db.DebtItems.Where(x => x.SourceDocumentId == invoice.Id).Select(x => x.OutstandingAmount).SingleAsync());
        Assert.Equal(1, await db.Documents.CountAsync(x => x.OriginalDocumentId == invoice.Id && x.Status == 1));
    }

    [AcceptanceFact]
    public async Task PurchaseReturnCompetesWithSaleForTheSameStock()
    {
        await using var fixture = await Fixture.CreateAsync(2, 200);
        using var sales = await fixture.LoginAsync("Admin");
        using var purchasing = await fixture.LoginAsync("Warehouse");
        var invoice = await fixture.BuyAsync(sales, 8, 100, 0);
        var sale = await fixture.NewSaleAsync(sales, 7, 100, 0, ReturnDate);
        var route = Returns + "/purchase";
        var returned = await CreateReturnAsync(purchasing, route, invoice.Id, invoice.Lines[0].Id, 5);
        await AssertSingleConcurrentSuccess(
            () => SendAsync(sales, $"{Documents}/{sale.Id}/post", new PostSaleRequest(sale.RowVersion), Guid.NewGuid()),
            () => SendAsync(purchasing, $"{route}/{returned.Id}/post", new PostReturnRequest(returned.RowVersion), Guid.NewGuid()),
            "_stock_insufficient");
        var db = fixture.Db;
        var stock = await db.StockBalances.SingleAsync(x => x.ProductId == fixture.ProductId);
        Assert.Contains(stock.QuantityBase, new decimal[] { 3, 5 });
        Assert.Equal(stock.QuantityBase * 100, stock.ValueVnd);
        Assert.Equal(stock.QuantityBase, await db.StockMovements.Where(x => x.ProductId == fixture.ProductId).SumAsync(x => x.QuantityDelta));
    }

    [AcceptanceFact]
    public async Task Tst29SaleRefundCompetesWithPurchaseCashDisbursement()
    {
        await using var fixture = await Fixture.CreateAsync(10, 1_000, 300_000);
        using var first = await fixture.LoginAsync("Admin");
        using var second = await fixture.LoginAsync("Admin");
        var invoice = await fixture.SellAsync(first, 1, 700_000, 700_000);
        var purchase = await fixture.NewPurchaseAsync(second, 1, 700_000, 700_000, ReturnDate);
        var route = Returns + "/sale";
        var refund = await CreateReturnAsync(first, route, invoice.Id, invoice.Lines[0].Id, 1);
        await AssertSingleConcurrentSuccess(
            () => SendAsync(first, $"{route}/{refund.Id}/post", new PostReturnRequest(refund.RowVersion, fixture.CashId, 700_000), Guid.NewGuid()),
            () => SendAsync(second, $"{Documents}/{purchase.Id}/post", new PostPurchaseRequest(purchase.RowVersion), Guid.NewGuid()),
            "_cash_insufficient");
        var db = fixture.Db;
        Assert.Equal(300_000, await db.CashBalances.Where(x => x.CashAccountId == fixture.CashId).Select(x => x.BalanceVnd).SingleAsync());
        Assert.Equal(300_000, await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.AmountDelta));
        Assert.Equal(1, await db.Documents.CountAsync(x => (x.Id == refund.Id || x.Id == purchase.Id) && x.Status == 1));
        Assert.Equal(1, await db.Payments.CountAsync(x => (x.SourceDocumentId == refund.Id || x.SourceDocumentId == purchase.Id) && x.Status == 1));
    }

    [AcceptanceFact]
    public async Task InsufficientRefundCashLeavesArStockAndDraftUntouched()
    {
        await using var fixture = await Fixture.CreateAsync(20, 900_000);
        using var client = await fixture.LoginAsync("Admin");
        var original = await fixture.SellAsync(client, 4, 60_000, 180_000);
        await fixture.BuyAsync(client, 3, 60_000, 180_000);
        var route = Returns + "/sale";
        var draft = await CreateReturnAsync(client, route, original.Id, original.Lines[0].Id, 2);
        var before = await ReadCountersAsync(fixture);
        var key = Guid.NewGuid();
        using var rejected = await SendAsync(client, $"{route}/{draft.Id}/post",
            new PostReturnRequest(draft.RowVersion, fixture.CashId, 60_000), key);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Contains("return_cash_insufficient", await rejected.Content.ReadAsStringAsync());
        await AssertDraftUntouchedAsync(fixture, original.Id, draft, key, before, 19, 900_000, 60_000, 0);
    }

    [AcceptanceFact]
    public async Task PostingFaultsRollBackLedgersCountersAndIdempotencyBeforeRetry()
    {
        await using var fixture = await Fixture.CreateAsync(20, 900_000);
        using var client = await fixture.LoginAsync("Admin");
        var original = await fixture.SellAsync(client, 4, 60_000, 180_000);
        var route = Returns + "/sale";
        var draft = await CreateReturnAsync(client, route, original.Id, original.Lines[0].Id, 2);
        var body = new PostReturnRequest(draft.RowVersion, fixture.CashId, 60_000);
        var before = await ReadCountersAsync(fixture);
        foreach (var table in new[] { "CashMovements", "AuditLogs", "IdempotencyRequests" })
        {
            var fault = new FailInsert(table);
            await using var faultyFactory = fixture.WithInterceptor(fault);
            using var faulty = await fixture.LoginAsync("Admin", faultyFactory);
            fault.Enabled = true;
            var key = Guid.NewGuid();
            using var rejected = await SendAsync(faulty, $"{route}/{draft.Id}/post", body, key);
            Assert.True(fault.Triggered);
            Assert.Equal(HttpStatusCode.InternalServerError, rejected.StatusCode);
            await AssertDraftUntouchedAsync(fixture, original.Id, draft, key, before, 16, 720_000, 60_000, 180_000);

            if (table == "IdempotencyRequests")
            {
                fault.Enabled = false;
                using var posted = await SendAsync(faulty, $"{route}/{draft.Id}/post", body, key);
                var result = await ReadAsync<ReturnDocumentResponse>(posted);
                await AssertLedgerAsync(fixture, original.Id, result, key, 18, 810_000, 0, 120_000, 90_000, -60_000, 7);
            }
        }
    }

    [AcceptanceFact]
    public async Task LostCommitResponseCanBeLookedUpAndReplayedWithoutNewEffects()
    {
        await using var fixture = await Fixture.CreateAsync(20, 900_000);
        using var client = await fixture.LoginAsync("Admin");
        var original = await fixture.SellAsync(client, 4, 60_000, 180_000);
        var route = Returns + "/sale";
        var draft = await CreateReturnAsync(client, route, original.Id, original.Lines[0].Id, 2);
        using var lost = fixture.CreateLossClient(client.DefaultRequestHeaders.Authorization!);
        var key = Guid.NewGuid();
        var body = new PostReturnRequest(draft.RowVersion, fixture.CashId, 60_000);
        await Assert.ThrowsAsync<HttpRequestException>(() => SendAsync(lost, $"{route}/{draft.Id}/post", body, key));
        using var lookup = await client.GetAsync($"{route}/{draft.Id}");
        var committed = await ReadAsync<ReturnDocumentResponse>(lookup);
        Assert.Equal(1, committed.Status);
        await AssertLedgerAsync(fixture, original.Id, committed, key, 18, 810_000, 0, 120_000, 90_000, -60_000, 7);
        using var replay = await SendAsync(client, $"{route}/{draft.Id}/post", body, key);
        var replayed = await ReadAsync<ReturnDocumentResponse>(replay);
        Assert.Equal(committed.RowVersion, replayed.RowVersion);
        Assert.Equal(committed.Number, replayed.Number);
        Assert.Equal(committed.PaymentNumber, replayed.PaymentNumber);
        await AssertLedgerAsync(fixture, original.Id, committed, key, 18, 810_000, 0, 120_000, 90_000, -60_000, 7);
    }

    private static async Task<(short Type, short Year, long Number)[]> ReadCountersAsync(Fixture fixture) =>
        (await fixture.Db.DocumentCounters.AsNoTracking().Where(x => x.StoreId == fixture.StoreId)
            .OrderBy(x => x.DocType).ThenBy(x => x.BusinessYear).ToListAsync())
        .Select(x => (x.DocType, x.BusinessYear, x.NextNumber)).ToArray();

    private static async Task AssertDraftUntouchedAsync(Fixture fixture, long originalId, ReturnDocumentResponse draft,
        Guid key, (short Type, short Year, long Number)[] counters, decimal quantity, decimal value, decimal debt, decimal cash)
    {
        var db = fixture.Db;
        Assert.Equal(counters, await ReadCountersAsync(fixture));
        var stored = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == draft.Id);
        Assert.Equal(0, stored.Status);
        Assert.Null(stored.Number);
        Assert.Equal(draft.RowVersion, stored.RowVersion);
        Assert.False(await db.StockMovements.AnyAsync(x => x.DocumentLineId == draft.Lines[0].Id));
        Assert.False(await db.DebtMovements.AnyAsync(x => x.SourceDocumentId == draft.Id));
        Assert.False(await db.Payments.AnyAsync(x => x.SourceDocumentId == draft.Id));
        Assert.False(await db.AuditLogs.AnyAsync(x => x.EntityId == draft.Id && x.Action.EndsWith("ReturnPosted")));
        Assert.False(await db.IdempotencyRequests.AnyAsync(x => x.Key == key));
        Assert.Equal(debt, await db.DebtItems.Where(x => x.SourceDocumentId == originalId).Select(x => x.OutstandingAmount).SingleAsync());
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == fixture.ProductId);
        Assert.Equal(quantity, stock.QuantityBase);
        Assert.Equal(value, stock.ValueVnd);
        Assert.Equal(cash, await db.CashBalances.Where(x => x.CashAccountId == fixture.CashId).Select(x => x.BalanceVnd).SingleAsync());
    }

    private static async Task AssertNoCostAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.TryGetProperty("purchaseCostVariance", out _));
        foreach (var line in json.RootElement.GetProperty("lines").EnumerateArray())
        {
            Assert.False(line.TryGetProperty("costAmount", out _));
            Assert.False(line.TryGetProperty("costUnitSnapshot", out _));
        }
    }

    private static async Task AssertSingleConcurrentSuccess(Func<Task<HttpResponseMessage>> first,
        Func<Task<HttpResponseMessage>> second, string conflictCode)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> SendAfterGateAsync(Func<Task<HttpResponseMessage>> send)
        {
            await gate.Task;
            return await send();
        }
        var one = SendAfterGateAsync(first);
        var two = SendAfterGateAsync(second);
        gate.SetResult();
        using var left = await one;
        using var right = await two;
        var results = new[] { left, right };
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains(conflictCode, await loser.Content.ReadAsStringAsync());
    }

    private static async Task AssertLedgerAsync(Fixture fixture, long originalId, ReturnDocumentResponse result, Guid key,
        decimal quantity, decimal value, decimal outstanding, decimal cash, decimal stockDelta, decimal cashDelta, short purpose)
    {
        var db = fixture.Db;
        var stock = await db.StockBalances.AsNoTracking().SingleAsync(x =>
            x.ProductId == fixture.ProductId && x.WarehouseId == fixture.WarehouseId);
        Assert.Equal(quantity, stock.QuantityBase);
        Assert.Equal(value, stock.ValueVnd);
        var movements = await db.StockMovements.Where(x => x.ProductId == fixture.ProductId).ToListAsync();
        Assert.Equal(quantity, movements.Sum(x => x.QuantityDelta));
        Assert.Equal(value, movements.Sum(x => x.ValueDelta));
        Assert.Equal(stockDelta, Assert.Single(movements, x => x.DocumentLineId == result.Lines[0].Id).ValueDelta);
        var debt = await db.DebtItems.AsNoTracking().SingleAsync(x => x.SourceDocumentId == originalId);
        Assert.Equal(outstanding, debt.OutstandingAmount);
        Assert.Equal(outstanding, await db.DebtMovements.Where(x => x.DebtItemId == debt.Id).SumAsync(x => x.AmountDelta));
        Assert.Equal(-result.DebtReduction, await db.DebtMovements.Where(x => x.SourceDocumentId == result.Id)
            .Select(x => x.AmountDelta).SingleAsync());
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == result.Id);
        Assert.Equal(purpose, payment.Purpose);
        Assert.Equal(result.RefundAmount, payment.Amount);
        Assert.Equal(cashDelta, await db.CashMovements.Where(x => x.PaymentId == payment.Id).Select(x => x.AmountDelta).SingleAsync());
        Assert.Equal(cash, await db.CashBalances.Where(x => x.CashAccountId == fixture.CashId).Select(x => x.BalanceVnd).SingleAsync());
        Assert.Equal(cash, await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.AmountDelta));
        var stored = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == result.Id);
        var audit = await db.AuditLogs.SingleAsync(x => x.EntityId == result.Id && x.Action.EndsWith("ReturnPosted"));
        var idempotency = await db.IdempotencyRequests.SingleAsync(x => x.Key == key);
        Assert.Equal(stored.PostedBy, audit.UserId);
        Assert.Equal(stored.PostedBy, idempotency.UserId);
        Assert.Equal(stored.PostedBy, payment.PostedByUserId);
        Assert.Equal(result.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), idempotency.ResultRef);
        foreach (var (type, number) in new[] { (stored.DocType, stored.Number), (payment.Direction == 1 ? (short)5 : (short)6, payment.Number) })
        {
            var next = await db.DocumentCounters.Where(x => x.StoreId == fixture.StoreId && x.DocType == type && x.BusinessYear == 2026)
                .Select(x => x.NextNumber).SingleAsync();
            Assert.Equal(next - 1, long.Parse(number!.Split('-')[^1], System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private static ReturnDraftRequest Draft(long originalId, long originalLineId, decimal quantity) =>
        new(originalId, ReturnDate, "QA T10", [new ReturnLineRequest(originalLineId, quantity)]);

    private static async Task<ReturnDocumentResponse> CreateReturnAsync(HttpClient client, string route, long id, long line, decimal quantity)
    {
        using var response = await SendAsync(client, route, Draft(id, line, quantity));
        return await ReadAsync<ReturnDocumentResponse>(response);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string url, object payload, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload) };
        if (key is { } value)
            request.Headers.Add("Idempotency-Key", value.ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode} for {response.RequestMessage?.RequestUri?.AbsolutePath}");
        return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());
    }

    private sealed class AcceptanceFactAttribute : FactAttribute
    {
        internal const string ConnectionVariable = "SALESMANAGEMENT_RETURNS_TEST_SQL_CONNECTION";

        public AcceptanceFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
                Skip = "Set the guarded T10 SQL QA fixture connection.";
        }
    }

    private sealed class Fixture(AppDbContext db, string connection, Factory factory, long storeId, long warehouseId,
        long productId, long unitId, long partnerId, long cashId) : IAsyncDisposable
    {
        public AppDbContext Db => db;
        public long StoreId => storeId;
        public long WarehouseId => warehouseId;
        public long ProductId => productId;
        public long CashId => cashId;

        public static async Task<Fixture> CreateAsync(decimal quantity, decimal value, decimal cashAmount = 0)
        {
            var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(AcceptanceFactAttribute.ConnectionVariable))
            {
                TrustServerCertificate = false, PersistSecurityInfo = false, Encrypt = SqlConnectionEncryptOption.Mandatory
            };
            Assert.Matches("^SalesManagement_T04_T10_[0-9]{17}$", builder.InitialCatalog);
            Assert.Equal(@"tcp:TUAN-VI\MSI", builder.DataSource, ignoreCase: true);
            Assert.Empty(builder.AttachDBFilename);
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
            var factory = new Factory(builder.ConnectionString);
            try
            {
                await db.Database.OpenConnectionAsync();
                await using (var guard = db.Database.GetDbConnection().CreateCommand())
                {
                    guard.CommandText = """
                        SELECT DB_NAME() FROM sys.dm_exec_connections
                        WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE'
                          AND UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) = N'TUAN-VI\MSI';
                        """;
                    Assert.Equal(builder.InitialCatalog, await guard.ExecuteScalarAsync());
                }
                if (!await db.Stores.AnyAsync())
                {
                    Assert.False(await db.Users.AnyAsync());
                    await using var scope = factory.Services.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<AdministrationService>().BootstrapAdminAsync(
                        "T04-FIXTURE-ADMIN", "Admin QA T10", NewPassword(), "Fixture QA T10", CancellationToken.None);
                }
                var store = await db.Stores.SingleAsync();
                var (seedActor, _) = await NewActorAsync(db, "Admin");
                var unit = await db.Units.OrderBy(x => x.Id).FirstAsync(x => x.IsActive);
                var marker = Marker();
                var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "Kho QA T10" };
                var product = new Product { StoreId = store.Id, Code = marker, Name = "Hàng QA T10", BaseUnitId = unit.Id };
                var partner = new Partner { StoreId = store.Id, Code = marker, FullName = "Đối tác QA T10", IsCustomer = true, IsSupplier = true };
                var cash = new CashAccount { StoreId = store.Id, Code = marker, Name = "Quỹ QA T10", Method = 1 };
                db.AddRange(warehouse, product, partner, cash);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                var openingLines = new List<OpeningLineRequest>
                {
                    new(OpeningKind.Stock, ProductId: product.Id, WarehouseId: warehouse.Id, UnitId: unit.Id,
                        QuantityEntered: quantity, ValueVnd: value)
                };
                if (cashAmount != 0)
                    openingLines.Add(new(OpeningKind.Cash, CashAccountId: cash.Id, ValueVnd: cashAmount));
                var clock = TimeProvider.System;
                var opening = new OpeningService(db, new PostingTransaction(db, clock), clock);
                var preview = await opening.PreviewAsync(new OpeningPreviewRequest(OpeningDate, marker, openingLines),
                    seedActor.Id, Guid.NewGuid(), CancellationToken.None);
                var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
                db.ChangeTracker.Clear();
                await opening.PostAsync(batch.Id, new OpeningPostRequest(batch.RowVersion), seedActor.Id, Guid.NewGuid(), CancellationToken.None);
                db.ChangeTracker.Clear();
                return new Fixture(db, builder.ConnectionString, factory, store.Id, warehouse.Id, product.Id, unit.Id, partner.Id, cash.Id);
            }
            catch
            {
                await db.DisposeAsync();
                await factory.DisposeAsync();
                throw;
            }
        }

        public async Task<HttpClient> LoginAsync(string role, Factory? customFactory = null)
        {
            var (user, password) = await NewActorAsync(db, role);
            var host = customFactory ?? factory;
            var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var result = await SendAsync(client, "/api/v1/auth/login", new LoginRequest(user.UsernameNormalized, password));
            var session = await ReadAsync<SessionResponse>(result);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            return client;
        }

        private static async Task<(User User, string Password)> NewActorAsync(AppDbContext db, string role)
        {
            var user = new User { UsernameNormalized = Marker(), DisplayName = "Người dùng QA T10", MustChangePassword = false };
            var password = NewPassword();
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            var roleId = await db.Roles.Where(x => x.Code == role).Select(x => x.Id).SingleAsync();
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return (user, password);
        }

        public async Task<SaleDocumentResponse> SellAsync(HttpClient client, decimal quantity, decimal price, decimal paid,
            DateOnly? date = null)
        {
            var draft = await NewSaleAsync(client, quantity, price, paid, date ?? SourceDate);
            using var post = await SendAsync(client, $"{Documents}/{draft.Id}/post", new PostSaleRequest(draft.RowVersion), Guid.NewGuid());
            return await ReadAsync<SaleDocumentResponse>(post);
        }

        public async Task<PurchaseDocumentResponse> BuyAsync(HttpClient client, decimal quantity, decimal price, decimal paid)
        {
            var draft = await NewPurchaseAsync(client, quantity, price, paid, SourceDate);
            using var post = await SendAsync(client, $"{Documents}/{draft.Id}/post", new PostPurchaseRequest(draft.RowVersion), Guid.NewGuid());
            return await ReadAsync<PurchaseDocumentResponse>(post);
        }

        public async Task<SaleDocumentResponse> NewSaleAsync(HttpClient client, decimal quantity, decimal price, decimal paid, DateOnly date)
        {
            using var create = await SendAsync(client, Documents,
                new SaleDraftRequest(partnerId, date, null, null, null, null, paid, paid > 0 ? cashId : null,
                    [new(productId, warehouseId, unitId, quantity, price)], DocType: "sale"));
            return await ReadAsync<SaleDocumentResponse>(create);
        }

        public async Task<PurchaseDocumentResponse> NewPurchaseAsync(HttpClient client, decimal quantity, decimal price, decimal paid, DateOnly date)
        {
            using var create = await SendAsync(client, Documents,
                new PurchaseDraftRequest(partnerId, date, null, null, null, null, paid, paid > 0 ? cashId : null,
                    [new(productId, warehouseId, unitId, quantity, price)], DocType: "purchase"));
            return await ReadAsync<PurchaseDocumentResponse>(create);
        }

        public async Task<SaleDocumentResponse> SellPackWithPromotionAsync(HttpClient client)
        {
            var pack = new CatalogUnit { Code = Marker(), Name = "Thùng QA T10" };
            db.Units.Add(pack);
            await db.SaveChangesAsync();
            db.ProductUnits.Add(new ProductUnit { StoreId = storeId, ProductId = productId, UnitId = pack.Id, FactorToBase = 3 });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            using var create = await SendAsync(client, Documents,
                new SaleDraftRequest(partnerId, SourceDate, null, null, 2m, null, 0, null,
                    [new(productId, warehouseId, pack.Id, 3, 34), new(productId, warehouseId, pack.Id, 1, 0, true)], DocType: "sale"));
            var draft = await ReadAsync<SaleDocumentResponse>(create);
            using var post = await SendAsync(client, $"{Documents}/{draft.Id}/post", new PostSaleRequest(draft.RowVersion), Guid.NewGuid());
            return await ReadAsync<SaleDocumentResponse>(post);
        }

        public async Task ChangeCatalogAsync(long packId)
        {
            var product = await db.Products.SingleAsync(x => x.Id == productId);
            var pack = await db.ProductUnits.SingleAsync(x => x.ProductId == productId && x.UnitId == packId);
            product.Name = "Tên hàng hiện hành";
            product.LastPurchasePrice = 80_000;
            pack.IsActive = false;
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }

        public Factory WithInterceptor(IInterceptor fault) => new(connection, fault);

        public HttpClient CreateLossClient(AuthenticationHeaderValue authorization)
        {
            var client = new HttpClient(new LoseResponse(factory.Server.CreateHandler())) { BaseAddress = new Uri("https://localhost") };
            client.DefaultRequestHeaders.Authorization = authorization;
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await db.DisposeAsync();
            await factory.DisposeAsync();
        }

        private static string Marker() => "QA10-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        private static string NewPassword() => "$aZ0!" + Guid.NewGuid().ToString("N");
    }

    private sealed class Factory(string connection, IInterceptor? fault = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging => logging.AddFilter<EventLogLoggerProvider>(_ => false));
            var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:SalesManagement"] = connection, ["Auth:SigningKeyBase64"] = signingKey }));
            if (fault is not null)
                builder.ConfigureServices(services => services.AddDbContext<AppDbContext>(options => options.AddInterceptors(fault)));
        }
    }

    private sealed class LoseResponse(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var response = await base.SendAsync(request, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            throw new HttpRequestException("Response lost after successful return commit.");
        }
    }

    private sealed class FailInsert(string table) : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public bool Triggered { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Reject(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Reject(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Reject(DbCommand command)
        {
            if (!Enabled || !command.CommandText.Contains($"INSERT INTO [dbo].[{table}]", StringComparison.Ordinal))
                return;
            Triggered = true;
            throw new InvalidOperationException("Simulated return persistence failure.");
        }
    }
}
