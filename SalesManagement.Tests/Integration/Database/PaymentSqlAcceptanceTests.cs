using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Contracts.Returning;

namespace SalesManagement.Tests.Integration.Database;

[Collection("T11 SQL fixture")]
public sealed partial class PaymentSqlAcceptanceTests
{
    [PaymentSqlFact]
    public async Task PostsOpeningAndInvoiceDebtsWithoutChangingRevenueOrStock()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var admin = await fixture.LoginAsync("Admin");
        var sale = await fixture.SellAsync(admin, 4, 60_000, 20_000);
        var sameDaySale = await fixture.SellAsync(admin, 2, 50_000);
        var purchase = await fixture.BuyAsync(admin, 4, 45_000);
        var saleReturn = await fixture.ReturnAsync(admin, "sale", sale.Id, sale.Lines[0].Id);
        var purchaseReturn = await fixture.ReturnAsync(admin, "purchase", purchase.Id, purchase.Lines[0].Id);
        Assert.Equal(60_000, saleReturn.DebtReduction);
        Assert.Equal(45_000, purchaseReturn.DebtReduction);

        var debts = await fixture.Debts.OrderBy(x => x.IssueDate).ThenBy(x => x.Id).ToListAsync();
        var openingAr = Assert.Single(debts, x => x.Direction == 1 && x.SourceOpeningLineId != null);
        var openingAp = Assert.Single(debts, x => x.Direction == 2 && x.SourceOpeningLineId != null);
        var saleAr = Assert.Single(debts, x => x.SourceDocumentId == sale.Id);
        var secondAr = Assert.Single(debts, x => x.SourceDocumentId == sameDaySale.Id);
        var purchaseAp = Assert.Single(debts, x => x.SourceDocumentId == purchase.Id);
        Assert.Equal(160_000, saleAr.OutstandingAmount);
        Assert.Equal(135_000, purchaseAp.OutstandingAmount);
        Assert.DoesNotContain(debts, x => x.SourceDocumentId == saleReturn.Id || x.SourceDocumentId == purchaseReturn.Id);

        var db = fixture.Db;
        var stockCount = await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId);
        var stockValue = await db.StockBalances.Where(x => x.ProductId == fixture.ProductId).Select(x => x.ValueVnd).SingleAsync();
        var revenue = await db.SalesProfitMovements.Where(x => x.DocumentId == sale.Id || x.DocumentId == sameDaySale.Id ||
            x.DocumentId == saleReturn.Id).SumAsync(x => x.NetRevenue);
        var existingInvoicePayment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == sale.Id);
        var cashBefore = await fixture.CashAsync();
        var statePath = $"{Payments}/open-debts?direction=1&partnerId={fixture.PartnerId}";
        var originalAr = (await GetAsync<PagedResult<OpenDebtResponse>>(admin, statePath)).Items;
        Assert.Equal(new[] { openingAr.Id, saleAr.Id, secondAr.Id }, originalAr.Select(x => x.Id));
        var suggestionPath = $"{Payments}/fifo?direction=1&partnerId={fixture.PartnerId}&amount=275000&businessDate=2026-12-23";
        var suggestion = await GetAsync<PaymentAllocationSuggestion>(admin, suggestionPath);
        Assert.Equal(new[] { new PaymentAllocationRequest(openingAr.Id, 100_000), new(saleAr.Id, 160_000), new(secondAr.Id, 15_000) },
            suggestion.Allocations);
        Assert.Equal(suggestion.Allocations, (await GetAsync<PaymentAllocationSuggestion>(admin, suggestionPath)).Allocations);
        Assert.Equal(cashBefore, await fixture.CashAsync());
        Assert.Equal(360_000, await fixture.Debts.Where(x => x.Direction == 1).SumAsync(x => x.OutstandingAmount));

        // Submit deliberately non-FIFO allocations. The suggestion must not replace the user's selection.
        var request = fixture.Draft(1, 140_000, new(openingAr.Id, 100_000), new(secondAr.Id, 40_000));
        var draft = await CreateAsync(admin, request);
        Assert.Equal(0, draft.Status);
        Assert.Null(draft.Number);
        Assert.Equal(cashBefore, await fixture.CashAsync());
        Assert.Empty(await db.DebtMovements.Where(x => x.SourcePaymentId == draft.Id).ToArrayAsync());
        Assert.Empty(await db.CashMovements.Where(x => x.PaymentId == draft.Id).ToArrayAsync());
        var key = Guid.NewGuid();
        var receipt = await PostAsync(admin, draft, key);
        Assert.StartsWith("PT-2026-", receipt.Number);
        Assert.Equal(1, receipt.Status);
        Assert.Equal(request.Allocations!.OrderBy(x => x.DebtItemId), receipt.Allocations.OrderBy(x => x.DebtItemId));
        Assert.Equal(160_000, await fixture.Debts.Where(x => x.Id == saleAr.Id).Select(x => x.OutstandingAmount).SingleAsync());
        await PostAsync(admin, await CreateAsync(admin, fixture.Draft(1, 160_000, new PaymentAllocationRequest(saleAr.Id, 160_000))));
        var expense = await PostAsync(admin, await CreateAsync(admin,
            fixture.Draft(2, 150_000, new(openingAp.Id, 100_000), new(purchaseAp.Id, 50_000))));
        Assert.StartsWith("PC-2026-", expense.Number);
        Assert.Equal(60_000, await fixture.Debts.Where(x => x.Direction == 1).SumAsync(x => x.OutstandingAmount));
        Assert.Equal(85_000, await fixture.Debts.Where(x => x.Direction == 2).SumAsync(x => x.OutstandingAmount));
        await PostAsync(admin, await CreateAsync(admin, fixture.Draft(2, 85_000, new PaymentAllocationRequest(purchaseAp.Id, 85_000))));
        var income = await PostAsync(admin, await CreateAsync(admin, fixture.Draft(3, 9_000)));
        var otherExpense = await PostAsync(admin, await CreateAsync(admin, fixture.Draft(4, 4_000)));
        Assert.Empty(income.Allocations);
        Assert.Empty(otherExpense.Allocations);
        Assert.Equal(cashBefore + 70_000, await fixture.CashAsync());
        Assert.Equal(stockCount, await db.StockMovements.CountAsync(x => x.ProductId == fixture.ProductId));
        Assert.Equal(stockValue, await db.StockBalances.Where(x => x.ProductId == fixture.ProductId).Select(x => x.ValueVnd).SingleAsync());
        Assert.Equal(revenue, await db.SalesProfitMovements.Where(x => x.DocumentId == sale.Id || x.DocumentId == sameDaySale.Id ||
            x.DocumentId == saleReturn.Id).SumAsync(x => x.NetRevenue));
        var storedInvoicePayment = await db.Payments.AsNoTracking().SingleAsync(x => x.SourceDocumentId == sale.Id);
        Assert.Equal(existingInvoicePayment.RowVersion, storedInvoicePayment.RowVersion);
        Assert.Equal(existingInvoicePayment.Amount, storedInvoicePayment.Amount);
        Assert.False(await db.DebtMovements.AnyAsync(x => x.SourcePaymentId == income.Id || x.SourcePaymentId == otherExpense.Id));
        foreach (var debt in await fixture.Debts.ToListAsync())
            Assert.Equal(debt.OutstandingAmount, await db.DebtMovements.Where(x => x.DebtItemId == debt.Id).SumAsync(x => x.AmountDelta));
        Assert.Equal(await fixture.CashAsync(), await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId).SumAsync(x => x.AmountDelta));
        var actor = long.Parse(new JwtSecurityTokenHandler().ReadJwtToken(admin.DefaultRequestHeaders.Authorization!.Parameter!).Subject,
            CultureInfo.InvariantCulture);
        var storedReceipt = await db.Payments.AsNoTracking().SingleAsync(x => x.Id == receipt.Id);
        Assert.Equal(actor, storedReceipt.PostedByUserId);
        Assert.Equal(actor, await db.IdempotencyRequests.Where(x => x.Key == key).Select(x => x.UserId).SingleAsync());
        Assert.Contains(await db.AuditLogs.Where(x => x.EntityType == "Payment" && x.EntityId == receipt.Id).ToListAsync(),
            x => x.UserId == actor && x.Action.Contains("Posted", StringComparison.Ordinal));
    }

    [PaymentSqlFact]
    public async Task FiltersLedgersAndEnforcesCashierScope()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var admin = await fixture.LoginAsync("Admin");
        using var cashier = await fixture.LoginAsync("Cashier");
        using var warehouse = await fixture.LoginAsync("Warehouse");
        using var anonymous = fixture.AnonymousClient();
        var sale = await fixture.SellAsync(admin, 2, 50_000, 20_000);
        var saleDebt = await fixture.Debts.SingleAsync(x => x.SourceDocumentId == sale.Id);
        var openingAr = await fixture.Debts.SingleAsync(x => x.Direction == 1 && x.SourceOpeningLineId != null);
        var openingAp = await fixture.Debts.SingleAsync(x => x.Direction == 2);
        var cashPath = $"{Reports}/cash-ledger?cashAccountId={fixture.CashId}&{Period}";
        var debtPath = $"{Reports}/debt-ledger?partnerId={fixture.PartnerId}&direction=1&{Period}";
        var summaryPath = $"{Reports}/debt-summary?partnerId={fixture.PartnerId}&{Period}";
        await AssertStatusAsync(anonymous.GetAsync(Payments), HttpStatusCode.Unauthorized);
        await AssertStatusAsync(warehouse.GetAsync(Payments), HttpStatusCode.Forbidden);
        foreach (var path in new[] { cashPath, debtPath, summaryPath })
        {
            await AssertStatusAsync(cashier.GetAsync(path), HttpStatusCode.Forbidden);
            await AssertStatusAsync(warehouse.GetAsync(path), HttpStatusCode.Forbidden);
        }
        var visible = await GetAsync<PagedResult<OpenDebtResponse>>(cashier,
            $"{Payments}/open-debts?direction=1&partnerId={fixture.PartnerId}");
        Assert.Equal(saleDebt.Id, Assert.Single(visible.Items).Id);
        await AssertStatusAsync(cashier.GetAsync($"{Payments}/open-debts?direction=2&partnerId={fixture.PartnerId}"), HttpStatusCode.Forbidden);
        foreach (var request in new[]
        {
            fixture.Draft(1, 1_000, new PaymentAllocationRequest(openingAr.Id, 1_000)),
            fixture.Draft(2, 1_000, new PaymentAllocationRequest(openingAp.Id, 1_000)),
            fixture.Draft(3, 1_000), fixture.Draft(4, 1_000)
        })
        {
            await AssertStatusAsync(SendAsync(cashier, Payments, request), HttpStatusCode.Forbidden);
            await AssertStatusAsync(SendAsync(warehouse, Payments, request), HttpStatusCode.Forbidden);
        }
        var restricted = await CreateAsync(admin, fixture.Draft(1, 1_000, new PaymentAllocationRequest(openingAr.Id, 1_000)));
        await AssertStatusAsync(cashier.GetAsync($"{Payments}/{restricted.Id}"), HttpStatusCode.NotFound);
        using (var deniedPost = await SendAsync(cashier, $"{Payments}/{restricted.Id}/post", new PostPaymentRequest(restricted.RowVersion), Guid.NewGuid()))
            Assert.Contains(deniedPost.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });

        var receipt = await PostAsync(cashier, await CreateAsync(cashier,
            fixture.Draft(1, 30_000, new PaymentAllocationRequest(saleDebt.Id, 30_000))));
        var expense = await PostAsync(admin, await CreateAsync(admin, fixture.Draft(4, 10_000)));
        var list = await GetAsync<PagedResult<PaymentSummary>>(cashier, $"{Payments}?pageSize=200");
        Assert.Contains(list.Items, x => x.Id == receipt.Id);
        Assert.DoesNotContain(list.Items, x => x.Id == restricted.Id || x.Id == expense.Id || x.Purpose != 1);
        var lookedUp = await GetAsync<PaymentResponse>(cashier, $"{Payments}/{receipt.Id}");
        Assert.Equal(receipt.Number, lookedUp.Number);
        Assert.Equal(receipt.Allocations, lookedUp.Allocations);

        var arLedger = await GetAsync<PeriodLedger<DebtLedgerLine>>(admin, debtPath);
        Assert.Equal(new LedgerTotals(180_000, 0, 30_000, 150_000), arLedger.Totals);
        var arRow = Assert.Single(arLedger.Movements.Items);
        Assert.Equal(receipt.Id, arRow.SourcePaymentId);
        Assert.Equal(-30_000, arRow.AmountDelta);
        var cashLedger = await GetAsync<PeriodLedger<CashLedgerLine>>(admin, cashPath);
        Assert.Equal(new LedgerTotals(1_020_000, 30_000, 10_000, 1_040_000), cashLedger.Totals);
        Assert.Equal(new long?[] { receipt.Id, expense.Id }, cashLedger.Movements.Items.Select(x => x.PaymentId));
        var summary = await GetAsync<PagedResult<DebtSummaryLine>>(admin, summaryPath);
        Assert.Equal(new LedgerTotals(180_000, 0, 30_000, 150_000), Assert.Single(summary.Items, x => x.Direction == 1).Totals);
        Assert.Equal(new LedgerTotals(100_000, 0, 0, 100_000), Assert.Single(summary.Items, x => x.Direction == 2).Totals);
        var invoiceLedger = await GetAsync<PeriodLedger<CashLedgerLine>>(admin,
            $"{Reports}/cash-ledger?cashAccountId={fixture.CashId}&fromDate=2026-12-21&toDate=2026-12-21");
        Assert.Equal(sale.Id, Assert.Single(invoiceLedger.Movements.Items).SourceDocumentId);
    }

    [PaymentSqlFact]
    public async Task RejectsInvalidAndStaleDraftsWithoutPosting()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var admin = await fixture.LoginAsync("Admin");
        var ar = await fixture.Debts.SingleAsync(x => x.Direction == 1);
        var ap = await fixture.Debts.SingleAsync(x => x.Direction == 2);
        var another = await Fixture.CreateAsync();
        await using var disposeAnother = another;
        var wrongPartner = await another.Debts.SingleAsync(x => x.Direction == 1);
        var valid = fixture.Draft(1, 50_000, new PaymentAllocationRequest(ar.Id, 50_000));
        foreach (var invalid in new[]
        {
            valid with { Amount = 0 }, valid with { Amount = 50_000.5m },
            valid with { Allocations = [new(ar.Id, 49_000)] },
            valid with { Allocations = [new(ar.Id, 25_000), new(ar.Id, 25_000)] },
            valid with { Allocations = [new(ap.Id, 50_000)] },
            valid with { Allocations = [new(wrongPartner.Id, 50_000)] },
            valid with { CashAccountId = long.MaxValue },
            fixture.Draft(3, 1_000) with { Note = " " }, fixture.Draft(4, 1_000, new PaymentAllocationRequest(ap.Id, 1_000))
        })
            await AssertStatusAsync(SendAsync(admin, Payments, invalid), HttpStatusCode.UnprocessableEntity);
        using (var above = await SendAsync(admin, Payments, fixture.Draft(1, 100_001, new PaymentAllocationRequest(ar.Id, 100_001))))
            Assert.Contains(above.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity });
        var draft = await CreateAsync(admin, valid);
        using var edit = await admin.PatchAsJsonAsync($"{Payments}/{draft.Id}",
            valid with { Amount = 40_000, Allocations = [new(ar.Id, 40_000)], ExpectedVersion = draft.RowVersion });
        var revised = await ReadAsync<PaymentResponse>(edit);
        Assert.False(draft.RowVersion.SequenceEqual(revised.RowVersion));
        var key = Guid.NewGuid();
        var before = await fixture.LedgerStateAsync(draft.Id, key);
        await AssertStatusAsync(admin.PatchAsJsonAsync($"{Payments}/{draft.Id}", valid with { ExpectedVersion = draft.RowVersion }), HttpStatusCode.Conflict);
        await AssertStatusAsync(SendAsync(admin, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(draft.RowVersion), key), HttpStatusCode.Conflict);
        await AssertStatusAsync(SendAsync(admin, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(revised.RowVersion)), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(before, await fixture.LedgerStateAsync(draft.Id, key));
        var posted = await PostAsync(admin, revised);
        await AssertStatusAsync(admin.PatchAsJsonAsync($"{Payments}/{draft.Id}", valid with { ExpectedVersion = posted.RowVersion }), HttpStatusCode.Conflict);
        var current = await GetAsync<PaymentResponse>(admin, $"{Payments}/{posted.Id}");
        Assert.Equal(posted.RowVersion, current.RowVersion);
        Assert.Equal(40_000, current.Amount);
    }

    [PaymentSqlFact]
    public async Task Tst13ConcurrentReceiptsCannotOverallocate()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var firstClient = await fixture.LoginAsync("Admin");
        using var secondClient = await fixture.LoginAsync("Admin");
        var ar = await fixture.Debts.SingleAsync(x => x.Direction == 1);
        var first = await CreateAsync(firstClient, fixture.Draft(1, 70_000, new PaymentAllocationRequest(ar.Id, 70_000)));
        var second = await CreateAsync(secondClient, fixture.Draft(1, 70_000, new PaymentAllocationRequest(ar.Id, 70_000)));
        await AssertOneSuccessfulPostAsync(fixture, firstClient, first, secondClient, second, 1_070_000);
        Assert.Equal(30_000, await fixture.Debts.Where(x => x.Id == ar.Id).Select(x => x.OutstandingAmount).SingleAsync());
        Assert.Equal(1, await fixture.Db.DebtMovements.CountAsync(x => x.DebtItemId == ar.Id && x.SourcePaymentId != null));
    }

    [PaymentSqlFact]
    public async Task Tst29ConcurrentExpensesCannotOverdraw()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var firstClient = await fixture.LoginAsync("Admin");
        using var secondClient = await fixture.LoginAsync("Admin");
        var first = await CreateAsync(firstClient, fixture.Draft(4, 700_000));
        var second = await CreateAsync(secondClient, fixture.Draft(4, 700_000));
        await AssertOneSuccessfulPostAsync(fixture, firstClient, first, secondClient, second, 300_000);
        Assert.Equal(200_000, await fixture.Debts.SumAsync(x => x.OutstandingAmount));
    }

    [PaymentSqlFact]
    public async Task ConcurrentIdenticalPostUsesAuthenticatedActorAndWritesOnlyOnce()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var admin = await fixture.LoginAsync("Admin");
        using var anotherActor = await fixture.LoginAsync("Cashier");
        static long Actor(HttpClient client) => long.Parse(
            new JwtSecurityTokenHandler().ReadJwtToken(client.DefaultRequestHeaders.Authorization!.Parameter!).Subject,
            CultureInfo.InvariantCulture);

        var actor = Actor(admin);
        var forgedActor = Actor(anotherActor);
        Assert.NotEqual(actor, forgedActor);
        var debt = await fixture.Debts.SingleAsync(x => x.Direction == 1);
        var draft = await CreateAsync(admin, fixture.Draft(1, 70_000, new PaymentAllocationRequest(debt.Id, 70_000)));
        var key = Guid.NewGuid();
        var path = $"{Payments}/{draft.Id}/post";
        var before = await fixture.LedgerStateAsync(draft.Id, key);
        var payload = new { expectedVersion = draft.RowVersion, userId = forgedActor };
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> PostOnGateAsync()
        {
            await start.Task;
            return await SendAsync(admin, path, payload, key);
        }
        var first = PostOnGateAsync();
        var second = PostOnGateAsync();
        start.SetResult();
        using var one = await first;
        using var two = await second;
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);
        Assert.Equal(HttpStatusCode.OK, two.StatusCode);
        Assert.Equal(await one.Content.ReadAsStringAsync(), await two.Content.ReadAsStringAsync());

        var after = await fixture.LedgerStateAsync(draft.Id, key);
        Assert.Equal(1, after.Status);
        Assert.NotNull(after.Number);
        Assert.NotEqual(before.Version, after.Version);
        Assert.Equal(before.Cash + 70_000, after.Cash);
        Assert.Equal(before.Debt - 70_000, after.Debt);
        Assert.Equal(before.NextNumber.GetValueOrDefault(1) + 1, after.NextNumber);
        Assert.Equal(before.AuditRows + 1, after.AuditRows);
        Assert.Equal(before.Allocations, after.Allocations);
        Assert.Equal(1, after.CashRows);
        Assert.Equal(1, after.DebtRows);
        Assert.Equal(1, after.IdempotencyRows);

        var db = fixture.Db;
        Assert.Equal(actor, await db.Payments.Where(x => x.Id == draft.Id).Select(x => x.PostedByUserId).SingleAsync());
        Assert.Equal(actor, await db.CashMovements.Where(x => x.PaymentId == draft.Id).Select(x => x.UserId).SingleAsync());
        Assert.Equal(actor, await db.DebtMovements.Where(x => x.SourcePaymentId == draft.Id).Select(x => x.UserId).SingleAsync());
        Assert.Equal(actor, await db.AuditLogs.Where(x => x.EntityType == "Payment" && x.Action == "PaymentPosted" &&
            x.EntityId == draft.Id).Select(x => x.UserId).SingleAsync());
        Assert.Equal(actor, await db.IdempotencyRequests.Where(x => x.Key == key).Select(x => x.UserId).SingleAsync());
    }

    [PaymentSqlFact]
    public async Task RollbackAndReplayPreserveAtomicState()
    {
        foreach (var table in new[] { "DebtMovements", "CashMovements", "AuditLogs", "IdempotencyRequests" })
        {
            var failure = new InsertFault(table);
            await using var fixture = await Fixture.CreateAsync(fault: failure);
            using var admin = await fixture.LoginAsync("Admin");
            var ar = await fixture.Debts.SingleAsync(x => x.Direction == 1);
            var draft = await CreateAsync(admin, fixture.Draft(1, 70_000, new PaymentAllocationRequest(ar.Id, 70_000)));
            var key = Guid.NewGuid();
            var before = await fixture.LedgerStateAsync(draft.Id, key);
            var request = new PostPaymentRequest(draft.RowVersion);
            failure.Enabled = true;
            await AssertStatusAsync(SendAsync(admin, $"{Payments}/{draft.Id}/post", request, key), HttpStatusCode.InternalServerError);
            Assert.True(failure.Triggered);
            failure.Enabled = false;
            Assert.Equal(before, await fixture.LedgerStateAsync(draft.Id, key));
            using var success = await SendAsync(admin, $"{Payments}/{draft.Id}/post", request, key);
            var posted = await ReadAsync<PaymentResponse>(success);
            var committed = await fixture.LedgerStateAsync(draft.Id, key);
            Assert.Equal(1, committed.CashRows);
            Assert.Equal(1, committed.DebtRows);
            Assert.Equal(1, committed.IdempotencyRows);
            Assert.Equal(1, committed.Allocations);
            Assert.Equal(30_000, await fixture.Debts.Where(x => x.Id == ar.Id).Select(x => x.OutstandingAmount).SingleAsync());
            using var replay = await SendAsync(admin, $"{Payments}/{draft.Id}/post", request, key);
            Assert.Equal(await success.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
            using var mismatch = await SendAsync(admin, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(posted.RowVersion), key);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            Assert.Contains("IDEMPOTENCY_MISMATCH", await mismatch.Content.ReadAsStringAsync());
            Assert.Equal(committed, await fixture.LedgerStateAsync(draft.Id, key));
        }
    }

    [PaymentSqlFact]
    public Task SaleReturnAndArReceiptCannotOverallocateSameDebt() => AssertReturnAndPaymentRaceAsync(sale: true);

    [PaymentSqlFact]
    public Task PurchaseReturnAndApExpenseCannotOverallocateSameDebt() => AssertReturnAndPaymentRaceAsync(sale: false);

    [PaymentSqlFact]
    public Task PurchaseAndOtherExpenseCannotOverdrawSameCashAccount() => AssertDocumentAndExpenseRaceAsync(refund: false);

    [PaymentSqlFact]
    public Task SaleRefundAndOtherExpenseCannotOverdrawSameCashAccount() => AssertDocumentAndExpenseRaceAsync(refund: true);

    [PaymentSqlFact]
    public async Task DifferentKeysCannotPostSamePaymentTwice()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var first = await fixture.LoginAsync("Admin");
        using var second = await fixture.LoginAsync("Admin");
        var debt = await fixture.Debts.SingleAsync(x => x.Direction == 1);
        var draft = await CreateAsync(first, fixture.Draft(1, 70_000, new PaymentAllocationRequest(debt.Id, 70_000)));
        var firstKey = Guid.NewGuid();
        var secondKey = Guid.NewGuid();
        var before = await fixture.LedgerStateAsync(draft.Id, firstKey);
        var path = $"{Payments}/{draft.Id}/post";
        var body = new PostPaymentRequest(draft.RowVersion);
        var firstWon = await RacePostsAsync(
            () => SendAsync(first, path, body, firstKey), "payment_not_draft",
            () => SendAsync(second, path, body, secondKey), "payment_not_draft");
        var after = await fixture.LedgerStateAsync(draft.Id, firstWon ? firstKey : secondKey);
        AssertPostedPaymentOnce(before, after, 70_000, -70_000, 1);
        Assert.False(await fixture.Db.IdempotencyRequests.AnyAsync(x => x.Key == (firstWon ? secondKey : firstKey)));
        Assert.Equal(30_000, await fixture.Debts.Where(x => x.Id == debt.Id).Select(x => x.OutstandingAmount).SingleAsync());
    }

    [PaymentSqlFact]
    public async Task LostPaymentResponseCanBeLookedUpAndReplayedAfterCommit()
    {
        await using var fixture = await Fixture.CreateAsync();
        using var admin = await fixture.LoginAsync("Admin");
        var debt = await fixture.Debts.SingleAsync(x => x.Direction == 1);
        var draft = await CreateAsync(admin, fixture.Draft(1, 70_000, new PaymentAllocationRequest(debt.Id, 70_000)));
        using var droppedResponse = fixture.LostPaymentResponseClient(admin.DefaultRequestHeaders.Authorization!, draft.Id);
        var key = Guid.NewGuid();
        var body = new PostPaymentRequest(draft.RowVersion);
        var path = $"{Payments}/{draft.Id}";
        var before = await fixture.LedgerStateAsync(draft.Id, key);
        await Assert.ThrowsAsync<HttpRequestException>(() => SendAsync(droppedResponse, $"{path}/post", body, key));
        var committed = await fixture.LedgerStateAsync(draft.Id, key);
        AssertPostedPaymentOnce(before, committed, 70_000, -70_000, 1);
        var lookup = await GetAsync<PaymentResponse>(admin, path);
        Assert.Equal(draft.Id, lookup.Id);
        Assert.Equal(1, lookup.Status);
        Assert.Equal(committed.Number, lookup.Number);
        Assert.Equal(committed.Version, Convert.ToHexString(lookup.RowVersion));
        Assert.Equal(draft.Allocations, lookup.Allocations);
        Assert.Equal(committed, await fixture.LedgerStateAsync(draft.Id, key));
        using var replay = await SendAsync(admin, $"{path}/post", body, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayed = await ReadAsync<PaymentResponse>(replay);
        Assert.Equal(lookup.Id, replayed.Id);
        Assert.Equal(lookup.Number, replayed.Number);
        Assert.Equal(lookup.RowVersion, replayed.RowVersion);
        Assert.Equal(lookup.Allocations, replayed.Allocations);
        Assert.Equal(committed, await fixture.LedgerStateAsync(draft.Id, key));
    }

    private static async Task AssertReturnAndPaymentRaceAsync(bool sale)
    {
        await using var fixture = await Fixture.CreateAsync();
        using var paymentClient = await fixture.LoginAsync("Admin");
        using var returnClient = await fixture.LoginAsync("Admin");
        var route = $"{Documents}/returns/{(sale ? "sale" : "purchase")}";
        var source = sale
            ? await CreateSaleSourceAsync(fixture, returnClient)
            : await CreatePurchaseSourceAsync(fixture, returnClient);
        var debt = await fixture.Debts.SingleAsync(x => x.SourceDocumentId == source.Id);
        Assert.Equal(sale ? 1 : 2, debt.Direction);
        Assert.Equal(200_000, debt.OutstandingAmount);
        var returned = await CreateReturnDraftAsync(returnClient, route, source.Id, source.LineId, PaymentDate);
        var draft = await CreateAsync(paymentClient, fixture.Draft(debt.Direction, 150_000,
            new PaymentAllocationRequest(debt.Id, 150_000)));
        var paymentKey = Guid.NewGuid();
        var returnKey = Guid.NewGuid();
        var before = await fixture.LedgerStateAsync(draft.Id, paymentKey);
        var returnType = (short)(sale ? 3 : 4);
        var counter = await fixture.CounterAsync(returnType);
        var stock = await fixture.StockAsync();
        var paymentWon = await RacePostsAsync(
            () => SendAsync(paymentClient, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(draft.RowVersion), paymentKey),
            "payment_allocation_exceeds_outstanding",
            () => SendAsync(returnClient, $"{route}/{returned.Id}/post", new PostReturnRequest(returned.RowVersion, ConfirmedRefundAmount: 0), returnKey),
            "return_refund_confirmation_required");

        var db = fixture.Db;
        var after = await fixture.LedgerStateAsync(draft.Id, paymentKey);
        var movement = Assert.Single(await db.DebtMovements.Where(x => x.DebtItemId == debt.Id &&
            (x.SourceDocumentId == returned.Id || x.SourcePaymentId == draft.Id)).ToListAsync());
        Assert.Equal(paymentWon ? -150_000 : -100_000, movement.AmountDelta);
        Assert.Equal(paymentWon ? (long?)draft.Id : null, movement.SourcePaymentId);
        Assert.Equal(paymentWon ? null : (long?)returned.Id, movement.SourceDocumentId);
        var outstanding = await fixture.Debts.Where(x => x.Id == debt.Id).Select(x => x.OutstandingAmount).SingleAsync();
        Assert.Equal(paymentWon ? 50_000 : 100_000, outstanding);
        Assert.Equal(outstanding, await db.DebtMovements.Where(x => x.DebtItemId == debt.Id).SumAsync(x => x.AmountDelta));
        Assert.Equal(stock + (paymentWon ? 0 : sale ? 1 : -1), await fixture.StockAsync());
        await AssertDocumentResultAsync(fixture, returned.Id, returned.RowVersion, returnKey, !paymentWon);
        Assert.Equal(counter + (paymentWon ? 0 : 1), await fixture.CounterAsync(returnType));
        Assert.False(await db.Payments.AnyAsync(x => x.SourceDocumentId == returned.Id));
        if (paymentWon)
            AssertPostedPaymentOnce(before, after, sale ? 150_000 : -150_000, -150_000, 1);
        else
            Assert.Equal(before with { Debt = before.Debt - 100_000 }, after);
        await AssertCashReconcilesAsync(fixture);
    }

    private static async Task<(long Id, long LineId)> CreateSaleSourceAsync(Fixture fixture, HttpClient client)
    {
        var source = await fixture.SellAsync(client, 2, 100_000);
        return (source.Id, source.Lines[0].Id);
    }

    private static async Task<(long Id, long LineId)> CreatePurchaseSourceAsync(Fixture fixture, HttpClient client)
    {
        var source = await fixture.BuyAsync(client, 2, 100_000);
        return (source.Id, source.Lines[0].Id);
    }

    private static async Task AssertDocumentAndExpenseRaceAsync(bool refund)
    {
        await using var fixture = await Fixture.CreateAsync(cash: refund ? 300_000 : 1_000_000);
        using var paymentClient = await fixture.LoginAsync("Admin");
        using var documentClient = await fixture.LoginAsync("Admin");
        const decimal amount = 700_000;
        long documentId;
        string path;
        byte[] version;
        object documentPayload;
        if (refund)
        {
            var source = await fixture.SellAsync(documentClient, 1, amount, amount);
            var route = $"{Documents}/returns/sale";
            var returned = await CreateReturnDraftAsync(documentClient, route, source.Id, source.Lines[0].Id, PaymentDate);
            (documentId, version, path) = (returned.Id, returned.RowVersion, $"{route}/{returned.Id}/post");
            documentPayload = new PostReturnRequest(version, fixture.CashId, amount);
        }
        else
        {
            var purchase = await fixture.CreatePurchaseDraftAsync(documentClient, 1, amount, amount, PaymentDate);
            (documentId, version, path) = (purchase.Id, purchase.RowVersion, $"{Documents}/{purchase.Id}/post");
            documentPayload = new PostPurchaseRequest(version);
        }

        var draft = await CreateAsync(paymentClient, fixture.Draft(4, amount));
        var paymentKey = Guid.NewGuid();
        var documentKey = Guid.NewGuid();
        var before = await fixture.LedgerStateAsync(draft.Id, paymentKey);
        Assert.Equal(1_000_000, before.Cash);
        var documentType = (short)(refund ? 3 : 2);
        var counter = await fixture.CounterAsync(documentType);
        var stock = await fixture.StockAsync();
        var paymentWon = await RacePostsAsync(
            () => SendAsync(paymentClient, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(draft.RowVersion), paymentKey),
            "payment_cash_insufficient",
            () => SendAsync(documentClient, path, documentPayload, documentKey),
            refund ? "return_cash_insufficient" : "purchase_cash_insufficient");

        var after = await fixture.LedgerStateAsync(draft.Id, paymentKey);
        Assert.Equal(300_000, after.Cash);
        Assert.Equal(stock + (paymentWon ? 0 : 1), await fixture.StockAsync());
        Assert.Equal(counter + (paymentWon ? 0 : 1), await fixture.CounterAsync(documentType));
        await AssertDocumentResultAsync(fixture, documentId, version, documentKey, !paymentWon);
        var db = fixture.Db;
        var postedSourcePayments = db.Payments.AsNoTracking().Where(x => x.SourceDocumentId == documentId && x.Status == 1);
        Assert.Equal(paymentWon ? 0 : 1, await postedSourcePayments.CountAsync());
        var debitRows = await db.CashMovements.Where(x => x.CashAccountId == fixture.CashId && x.AmountDelta < 0).ToListAsync();
        var debit = Assert.Single(debitRows);
        Assert.Equal(-amount, debit.AmountDelta);
        Assert.Equal(paymentWon ? draft.Id : await postedSourcePayments.Select(x => x.Id).SingleAsync(), debit.PaymentId);
        if (paymentWon)
            AssertPostedPaymentOnce(before, after, -amount, 0, 0);
        else
            Assert.Equal(before with { Cash = 300_000, NextNumber = before.NextNumber.GetValueOrDefault(1) + 1 }, after);
        await AssertCashReconcilesAsync(fixture);
    }

    private static async Task AssertDocumentResultAsync(Fixture fixture, long documentId, byte[] initialVersion, Guid key, bool posted)
    {
        var db = fixture.Db;
        var document = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == documentId);
        Assert.Equal(posted ? 1 : 0, document.Status);
        Assert.Equal(posted, document.Number is not null);
        Assert.Equal(posted, !initialVersion.SequenceEqual(document.RowVersion));
        Assert.Equal(posted, await db.IdempotencyRequests.AnyAsync(x => x.Key == key));
        Assert.Equal(posted ? 1 : 0, await db.AuditLogs.CountAsync(x => x.EntityType == "Document" && x.EntityId == documentId &&
            x.Action.EndsWith("Posted")));
        var lineIds = db.DocumentLines.Where(x => x.DocumentId == documentId).Select(x => x.Id);
        Assert.Equal(posted ? 1 : 0, await db.StockMovements.CountAsync(x => x.DocumentLineId.HasValue &&
            lineIds.Contains(x.DocumentLineId.Value)));
    }

    private static async Task AssertCashReconcilesAsync(Fixture fixture) =>
        Assert.Equal(await fixture.CashAsync(), await fixture.Db.CashMovements.Where(x => x.CashAccountId == fixture.CashId)
            .SumAsync(x => x.AmountDelta));

    private static void AssertPostedPaymentOnce(LedgerState before, LedgerState after, decimal cashDelta, decimal debtDelta, int debtRows)
    {
        Assert.Equal(1, after.Status);
        Assert.NotNull(after.Number);
        Assert.NotEqual(before.Version, after.Version);
        Assert.Equal(before.Cash + cashDelta, after.Cash);
        Assert.Equal(before.Debt + debtDelta, after.Debt);
        Assert.Equal(before.NextNumber.GetValueOrDefault(1) + 1, after.NextNumber);
        Assert.Equal(before.AuditRows + 1, after.AuditRows);
        Assert.Equal(before.Allocations, after.Allocations);
        Assert.Equal(1, after.CashRows);
        Assert.Equal(debtRows, after.DebtRows);
        Assert.Equal(1, after.IdempotencyRows);
    }

    private static async Task<bool> RacePostsAsync(Func<Task<HttpResponseMessage>> first, string firstConflict,
        Func<Task<HttpResponseMessage>> second, string secondConflict)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> SendAfterGateAsync(Func<Task<HttpResponseMessage>> post)
        {
            await gate.Task;
            return await post();
        }
        var firstTask = SendAfterGateAsync(first);
        var secondTask = SendAfterGateAsync(second);
        gate.SetResult();
        using var one = await firstTask;
        using var two = await secondTask;
        var firstWon = one.StatusCode == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, (firstWon ? one : two).StatusCode);
        var rejected = firstWon ? two : one;
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Contains(firstWon ? secondConflict : firstConflict, await rejected.Content.ReadAsStringAsync());
        return firstWon;
    }

    private static async Task AssertOneSuccessfulPostAsync(Fixture fixture, HttpClient firstClient, PaymentResponse first,
        HttpClient secondClient, PaymentResponse second, decimal expectedCash)
    {
        var firstKey = Guid.NewGuid();
        var secondKey = Guid.NewGuid();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> PostOnGateAsync(HttpClient client, PaymentResponse draft, Guid key)
        {
            await gate.Task;
            return await SendAsync(client, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(draft.RowVersion), key);
        }
        var firstTask = PostOnGateAsync(firstClient, first, firstKey);
        var secondTask = PostOnGateAsync(secondClient, second, secondKey);
        gate.SetResult();
        using var left = await firstTask;
        using var right = await secondTask;
        Assert.Single(new[] { left, right }, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(new[] { left, right }, response => response.StatusCode == HttpStatusCode.Conflict);
        var leftState = await fixture.LedgerStateAsync(first.Id, firstKey);
        var rightState = await fixture.LedgerStateAsync(second.Id, secondKey);
        var states = new[] { leftState, rightState };
        var winner = Assert.Single(states, state => state.Status == 1);
        var loser = Assert.Single(states, state => state.Status == 0);
        Assert.NotNull(winner.Number);
        Assert.Null(loser.Number);
        Assert.Equal(1, winner.CashRows);
        Assert.Equal(1, winner.IdempotencyRows);
        Assert.Equal(0, loser.CashRows);
        Assert.Equal(0, loser.DebtRows);
        Assert.Equal(0, loser.IdempotencyRows);
        Assert.Equal(expectedCash, await fixture.CashAsync());
    }
}
