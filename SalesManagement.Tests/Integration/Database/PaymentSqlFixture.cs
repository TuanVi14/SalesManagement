using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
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
using SalesManagement.Contracts.Opening;
using SalesManagement.Contracts.Payments;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Contracts.Returning;
using SalesManagement.Contracts.Selling;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Database;

public sealed partial class PaymentSqlAcceptanceTests
{
    private const string Payments = "/api/v1/payments";
    private const string Documents = "/api/v1/documents";
    private const string Reports = "/api/v1/reports";
    private static readonly DateOnly OpeningDate = new(2026, 12, 20);
    private static readonly DateOnly SourceDate = OpeningDate.AddDays(1);
    private static readonly DateOnly ReturnDate = SourceDate.AddDays(1);
    private static readonly DateOnly PaymentDate = ReturnDate.AddDays(1);
    private const string Period = "fromDate=2026-12-23&toDate=2026-12-23";

    private sealed class PaymentSqlFactAttribute : FactAttribute
    {
        public const string ConnectionVariable = "SALESMANAGEMENT_PAYMENTS_TEST_SQL_CONNECTION";

        public PaymentSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
                Skip = "Set the guarded T11 SQL QA fixture connection.";
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object payload, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        if (key is { } value)
            request.Headers.Add("Idempotency-Key", value.ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode} for {response.RequestMessage?.RequestUri?.AbsolutePath}");
        return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        return await ReadAsync<T>(response);
    }

    private static async Task<PaymentResponse> CreateAsync(HttpClient client, PaymentDraftRequest request)
    {
        using var response = await SendAsync(client, Payments, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<PaymentResponse>(response);
    }

    private static async Task<PaymentResponse> PostAsync(HttpClient client, PaymentResponse draft, Guid? key = null)
    {
        using var response = await SendAsync(client, $"{Payments}/{draft.Id}/post", new PostPaymentRequest(draft.RowVersion), key ?? Guid.NewGuid());
        return await ReadAsync<PaymentResponse>(response);
    }

    private static async Task AssertStatusAsync(Task<HttpResponseMessage> responseTask, HttpStatusCode status)
    {
        using var response = await responseTask;
        Assert.Equal(status, response.StatusCode);
    }

    private sealed class Fixture(AppDbContext db, Factory factory, long storeId, long warehouseId, long productId,
        long unitId, long partnerId, long cashId) : IAsyncDisposable
    {
        public AppDbContext Db => db;
        public long StoreId => storeId;
        public long ProductId => productId;
        public long PartnerId => partnerId;
        public long CashId => cashId;

        public static async Task<Fixture> CreateAsync(decimal ar = 100_000, decimal ap = 100_000, decimal cash = 1_000_000,
            IInterceptor? fault = null)
        {
            var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(PaymentSqlFactAttribute.ConnectionVariable))
            {
                TrustServerCertificate = false,
                PersistSecurityInfo = false,
                Encrypt = SqlConnectionEncryptOption.Mandatory
            };
            Assert.Matches("^SalesManagement_T04_T11_[0-9]{17}$", connection.InitialCatalog);
            Assert.Equal(@"tcp:TUAN-VI\MSI", connection.DataSource, ignoreCase: true);
            Assert.True(connection.IntegratedSecurity);
            Assert.Empty(connection.AttachDBFilename);
            var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var host = new Factory(connection.ConnectionString, fault);
            try
            {
                await context.Database.OpenConnectionAsync();
                await using (var guard = context.Database.GetDbConnection().CreateCommand())
                {
                    guard.CommandText = """
                        SELECT DB_NAME() FROM sys.dm_exec_connections
                        WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE'
                          AND UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) = N'TUAN-VI\MSI';
                        """;
                    Assert.Equal(connection.InitialCatalog, await guard.ExecuteScalarAsync());
                }
                if (!await context.Stores.AnyAsync())
                {
                    Assert.False(await context.Users.AnyAsync());
                    await using var scope = host.Services.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<AdministrationService>().BootstrapAdminAsync(
                        "T04-FIXTURE-ADMIN", "Admin QA T11", NewPassword(), "Fixture QA T11", CancellationToken.None);
                }
                var store = await context.Stores.SingleAsync();
                var (seedActor, _) = await NewActorAsync(context, "Admin");
                var unitId = await context.Units.Where(x => x.IsActive).OrderBy(x => x.Id).Select(x => x.Id).FirstAsync();
                var marker = Marker();
                var warehouse = new Warehouse { StoreId = store.Id, Code = marker, Name = "Kho QA T11" };
                var product = new Product { StoreId = store.Id, Code = marker, Name = "Hàng QA T11", BaseUnitId = unitId };
                var partner = new Partner { StoreId = store.Id, Code = marker, FullName = "Đối tác QA T11", IsCustomer = true, IsSupplier = true };
                var account = new CashAccount { StoreId = store.Id, Code = marker, Name = "Quỹ QA T11", Method = 1 };
                context.AddRange(warehouse, product, partner, account);
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();

                var lines = new List<OpeningLineRequest>
                {
                    new(OpeningKind.Stock, ProductId: product.Id, WarehouseId: warehouse.Id, UnitId: unitId,
                        QuantityEntered: 20, ValueVnd: 900_000)
                };
                if (ar > 0)
                    lines.Add(new(OpeningKind.Receivable, PartnerId: partner.Id, ValueVnd: ar, SourceRef: marker + "-AR"));
                if (ap > 0)
                    lines.Add(new(OpeningKind.Payable, PartnerId: partner.Id, ValueVnd: ap, SourceRef: marker + "-AP"));
                if (cash > 0)
                    lines.Add(new(OpeningKind.Cash, CashAccountId: account.Id, ValueVnd: cash));
                var clock = TimeProvider.System;
                var opening = new OpeningService(context, new PostingTransaction(context, clock), clock);
                var preview = await opening.PreviewAsync(new OpeningPreviewRequest(OpeningDate, marker, lines),
                    seedActor.Id, Guid.NewGuid(), CancellationToken.None);
                var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
                context.ChangeTracker.Clear();
                await opening.PostAsync(batch.Id, new OpeningPostRequest(batch.RowVersion), seedActor.Id, Guid.NewGuid(), CancellationToken.None);
                context.ChangeTracker.Clear();
                return new Fixture(context, host, store.Id, warehouse.Id, product.Id, unitId, partner.Id, account.Id);
            }
            catch
            {
                await context.DisposeAsync();
                await host.DisposeAsync();
                throw;
            }
        }

        public async Task<HttpClient> LoginAsync(string role)
        {
            var (actor, password) = await NewActorAsync(db, role);
            var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            try
            {
                using var response = await SendAsync(client, "/api/v1/auth/login", new LoginRequest(actor.UsernameNormalized, password));
                var session = await ReadAsync<SessionResponse>(response);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        public HttpClient AnonymousClient() =>
            factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        public HttpClient LostPaymentResponseClient(AuthenticationHeaderValue authorization, long paymentId)
        {
            var handler = new LosePaymentResponse(factory.Server.CreateHandler(), $"{Payments}/{paymentId}/post");
            var client = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
            client.DefaultRequestHeaders.Authorization = authorization;
            return client;
        }

        public async Task<SaleDocumentResponse> SellAsync(HttpClient client, decimal quantity, decimal price, decimal paid = 0)
        {
            using var create = await SendAsync(client, Documents,
                new SaleDraftRequest(partnerId, SourceDate, null, null, null, null, paid, paid > 0 ? cashId : null,
                    [new(productId, warehouseId, unitId, quantity, price)], DocType: "sale"));
            var draft = await ReadAsync<SaleDocumentResponse>(create);
            using var post = await SendAsync(client, $"{Documents}/{draft.Id}/post", new PostSaleRequest(draft.RowVersion), Guid.NewGuid());
            return await ReadAsync<SaleDocumentResponse>(post);
        }

        public async Task<PurchaseDocumentResponse> BuyAsync(HttpClient client, decimal quantity, decimal price)
        {
            var draft = await CreatePurchaseDraftAsync(client, quantity, price, 0, SourceDate);
            using var post = await SendAsync(client, $"{Documents}/{draft.Id}/post", new PostPurchaseRequest(draft.RowVersion), Guid.NewGuid());
            return await ReadAsync<PurchaseDocumentResponse>(post);
        }

        public async Task<PurchaseDocumentResponse> CreatePurchaseDraftAsync(HttpClient client, decimal quantity, decimal price,
            decimal paid, DateOnly date)
        {
            using var response = await SendAsync(client, Documents,
                new PurchaseDraftRequest(partnerId, date, null, null, null, null, paid, paid > 0 ? cashId : null,
                    [new(productId, warehouseId, unitId, quantity, price)], DocType: "purchase"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return await ReadAsync<PurchaseDocumentResponse>(response);
        }

        public async Task<ReturnDocumentResponse> ReturnAsync(HttpClient client, string kind, long id, long lineId)
        {
            var route = $"{Documents}/returns/{kind}";
            var draft = await CreateReturnDraftAsync(client, route, id, lineId, ReturnDate);
            using var post = await SendAsync(client, $"{route}/{draft.Id}/post", new PostReturnRequest(draft.RowVersion), Guid.NewGuid());
            return await ReadAsync<ReturnDocumentResponse>(post);
        }

        public async Task<decimal> StockAsync() => await db.StockBalances.Where(x => x.ProductId == productId)
            .Select(x => x.QuantityBase).SingleAsync();

        public async Task<long> CounterAsync(short type) => await db.DocumentCounters
            .Where(x => x.StoreId == storeId && x.DocType == type && x.BusinessYear == PaymentDate.Year)
            .Select(x => (long?)x.NextNumber).SingleOrDefaultAsync() ?? 1;

        public IQueryable<DebtItem> Debts => db.DebtItems.AsNoTracking().Where(x => x.StoreId == storeId && x.PartnerId == partnerId);

        public async Task<decimal> CashAsync() => await db.CashBalances.Where(x => x.CashAccountId == cashId)
            .Select(x => (decimal?)x.BalanceVnd).SingleOrDefaultAsync() ?? 0;

        public PaymentDraftRequest Draft(short purpose, decimal amount, params PaymentAllocationRequest[] allocations) =>
            new(purpose, purpose is 1 or 2 ? partnerId : null, cashId, PaymentDate, amount, "Phiếu QA T11", allocations);

        public async Task<LedgerState> LedgerStateAsync(long paymentId, Guid key)
        {
            var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.StoreId == storeId && x.Id == paymentId);
            var counterType = payment.Direction == 1 ? 5 : 6;
            return new LedgerState(payment.Status, payment.Number, Convert.ToHexString(payment.RowVersion), await CashAsync(),
                await Debts.SumAsync(x => x.OutstandingAmount),
                await db.CashMovements.CountAsync(x => x.PaymentId == paymentId),
                await db.DebtMovements.CountAsync(x => x.SourcePaymentId == paymentId),
                await db.PaymentAllocations.CountAsync(x => x.PaymentId == paymentId),
                await db.AuditLogs.CountAsync(x => x.EntityType == "Payment" && x.EntityId == paymentId),
                await db.DocumentCounters.Where(x => x.StoreId == storeId && x.DocType == counterType && x.BusinessYear == PaymentDate.Year)
                    .Select(x => (long?)x.NextNumber).SingleOrDefaultAsync(),
                await db.IdempotencyRequests.CountAsync(x => x.Key == key));
        }

        private static async Task<(User, string)> NewActorAsync(AppDbContext context, string role)
        {
            var user = new User { UsernameNormalized = Marker(), DisplayName = "Người dùng QA T11", MustChangePassword = false };
            var password = NewPassword();
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            context.Users.Add(user);
            await context.SaveChangesAsync();
            var roleId = await context.Roles.Where(x => x.Code == role).Select(x => x.Id).SingleAsync();
            context.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            return (user, password);
        }

        public async ValueTask DisposeAsync()
        {
            await db.DisposeAsync();
            await factory.DisposeAsync();
        }

        private static string Marker() => "QA11-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        private static string NewPassword() => "$aZ0!" + Guid.NewGuid().ToString("N");
    }

    private static async Task<ReturnDocumentResponse> CreateReturnDraftAsync(HttpClient client, string route,
        long originalId, long lineId, DateOnly date)
    {
        using var response = await SendAsync(client, route, new ReturnDraftRequest(originalId, date, null, [new(lineId, 1)]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<ReturnDocumentResponse>(response);
    }

    private sealed class LosePaymentResponse(HttpMessageHandler inner, string path) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(path, request.RequestUri?.AbsolutePath);
            using var response = await base.SendAsync(request, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            throw new HttpRequestException("Response lost after successful payment commit.");
        }
    }

    private sealed record LedgerState(short Status, string? Number, string Version, decimal Cash, decimal Debt,
        int CashRows, int DebtRows, int Allocations, int AuditRows, long? NextNumber, int IdempotencyRows);

    private sealed class Factory(string connection, IInterceptor? fault) : WebApplicationFactory<Program>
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

    private sealed class InsertFault(string table) : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public bool Triggered { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Check(DbCommand command)
        {
            if (!Enabled || !command.CommandText.Contains($"INSERT INTO [dbo].[{table}]", StringComparison.Ordinal))
                return;
            Triggered = true;
            throw new InvalidOperationException("Simulated T11 SQL persistence failure.");
        }
    }
}
