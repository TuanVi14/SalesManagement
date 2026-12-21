using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Extensions.Options;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Api;

public sealed class CatalogApiTests
{
    private const string Products = "products";
    private const string Partners = "partners";
    private static readonly Uri Endpoint = new("https://localhost/api/v1/");

    [Fact]
    public async Task CatalogPoliciesRequireSessionAndRejectInsufficientPermissions()
    {
        using var fixture = new CatalogFactory("", 1);
        using var anonymous = fixture.Client();
        using var noPermissions = fixture.Client("none");
        using var readOnly = fixture.Client("read");
        using var passwordChange = fixture.Client("change-password");
        await ExpectStatusAsync(anonymous, HttpMethod.Get, Products, HttpStatusCode.Unauthorized);
        await ExpectStatusAsync(noPermissions, HttpMethod.Get, Products, HttpStatusCode.Forbidden);
        await ExpectStatusAsync(passwordChange, HttpMethod.Get, Products, HttpStatusCode.Forbidden);
        foreach (var route in new[] { Products, Partners, "units", "product-groups", "partner-groups", "warehouses", "cash-accounts" })
        {
            await ExpectStatusAsync(readOnly, HttpMethod.Post, route, HttpStatusCode.Forbidden, new { });
            await ExpectStatusAsync(readOnly, HttpMethod.Patch, $"{route}/1", HttpStatusCode.Forbidden, new { });
            await ExpectStatusAsync(readOnly, HttpMethod.Patch, $"{route}/1/status", HttpStatusCode.Forbidden, new { });
        }
    }

    [CatalogSqlFact]
    public async Task ProductValidationSearchPaginationAndConcurrentUpdatesUseSqlServer()
    {
        using var fixture = await OpenFixtureAsync();
        using var admin = fixture.Client("admin");
        using var readOnly = fixture.Client("read");
        using var writer = fixture.Client("write");
        var marker = Marker();
        var bottle = await CreateItemAsync(admin, "units", new(marker + "-CH", "Chai thử"));
        var carton = await CreateItemAsync(admin, "units", new(marker + "-TH", "Thùng thử"));
        var group = await CreateItemAsync(admin, "product-groups", new(marker + "-GR", "Nước uống thử"));
        await ExpectFieldAsync(admin, HttpMethod.Post, "product-groups", HttpStatusCode.Conflict, "code",
            new CatalogItemRequest(" " + group.Code.ToLowerInvariant() + " ", "Nhóm trùng thử"));
        var request = new ProductRequest(marker + "-A", "Nước ép ổi " + marker, group.Id, "Đồ uống",
            bottle.Id, 1234.123456m, null, 3.123456m, true, null,
            [new(bottle.Id, 1m, marker + "-BC1"), new(carton.Id, 12m, marker + "-BC2")]);
        var product = await ReadAsync<ProductResponse>(admin, HttpMethod.Post, Products, HttpStatusCode.Created, request);
        Assert.Equal(request.DefaultSalePrice, product.DefaultSalePrice);
        Assert.Null(product.LastPurchasePrice);
        Assert.Equal(request.MinStockBase, product.MinStockBase);
        Assert.Equal(12m, Assert.Single(product.Units, unit => unit.UnitId == carton.Id).FactorToBase);

        await ExpectFieldAsync(admin, HttpMethod.Post, Products, HttpStatusCode.Conflict, "code",
            request with { Code = " " + request.Code.ToLowerInvariant() + " " });
        await ExpectFieldAsync(admin, HttpMethod.Post, Products, HttpStatusCode.Conflict, "barcode",
            request with { Code = marker + "-B" });
        await ExpectFieldAsync(admin, HttpMethod.Post, Products, HttpStatusCode.Conflict, "unitId",
            request with { Code = marker + "-B", Units = [request.Units[0], request.Units[0]] });
        foreach (var factor in new[] { 0m, -1m, 1.1234567m })
        {
            await ExpectFieldAsync(admin, HttpMethod.Post, Products, HttpStatusCode.UnprocessableEntity, "factorToBase",
                request with { Code = marker + "-B", Units = [new(bottle.Id, 1m, null), new(carton.Id, factor, null)] });
        }

        var second = await ReadAsync<ProductResponse>(admin, HttpMethod.Post, Products, HttpStatusCode.Created,
            request with { Code = marker + "-B", Units = [new(bottle.Id, 1m, null), new(carton.Id, 2.500001m, null)] });
        Assert.Equal(2.500001m, Assert.Single(second.Units, item => item.UnitId == carton.Id).FactorToBase);
        var filter = $"{Products}?search={Uri.EscapeDataString("NƯỚC ÉP ỔI " + marker)}&groupId={group.Id}";
        var firstPage = await ReadAsync<PagedResult<ProductResponse>>(admin, HttpMethod.Get, filter + "&pageSize=1&sort=code");
        var nextPage = await ReadAsync<PagedResult<ProductResponse>>(admin, HttpMethod.Get, filter + "&pageSize=1&sort=code&page=2");
        Assert.Equal(2, firstPage.TotalCount);
        Assert.Equal(product.Id, Assert.Single(firstPage.Items).Id);
        Assert.Equal(second.Id, Assert.Single(nextPage.Items).Id);
        var defaultPage = await ReadAsync<PagedResult<ProductResponse>>(admin, HttpMethod.Get, Products + "?search=" + marker + "-BC2");
        Assert.Equal(50, defaultPage.PageSize);
        Assert.Equal(product.Id, Assert.Single(defaultPage.Items).Id);
        foreach (var invalidQuery in new[] { "pageSize=201", "sort=defaultSalePrice" })
            await ExpectStatusAsync(admin, HttpMethod.Get, Products + "?" + invalidQuery, HttpStatusCode.BadRequest);

        var detail = $"{Products}/{product.Id}";
        const decimal lastPurchasePrice = 1000.654321m;
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            // This test seeds a price saved by prior purchasing, which T06 may only read.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Products.SingleAsync(item => item.Id == product.Id);
            row.LastPurchasePrice = lastPurchasePrice;
            await db.SaveChangesAsync();
        }

        product = await ReadAsync<ProductResponse>(admin, HttpMethod.Get, detail);
        Assert.Equal(lastPurchasePrice, product.LastPurchasePrice);
        var publicDetail = await ReadAsync<JsonElement>(readOnly, HttpMethod.Get, detail);
        Assert.False(publicDetail.TryGetProperty("lastPurchasePrice", out _));
        Assert.False(publicDetail.TryGetProperty("costAmount", out _));
        var publicPage = await ReadAsync<JsonElement>(readOnly, HttpMethod.Get, Products + "?search=" + marker + "-BC2");
        Assert.False(publicPage.GetProperty("items")[0].TryGetProperty("lastPurchasePrice", out _));
        var attemptedPrice = request with { RowVersion = product.RowVersion, LastPurchasePrice = 999m };
        await ExpectStatusAsync(writer, HttpMethod.Patch, detail, HttpStatusCode.Forbidden, attemptedPrice);
        await ExpectFieldAsync(admin, HttpMethod.Patch, detail, HttpStatusCode.UnprocessableEntity, "lastPurchasePrice", attemptedPrice);

        var changes = new[] { " Thứ nhất", " Thứ hai" }.Select(suffix =>
            SendAsync(admin, HttpMethod.Patch, detail, request with { Name = request.Name + suffix, RowVersion = product.RowVersion }));
        var responses = await Task.WhenAll(changes);
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        }
        finally
        {
            Array.ForEach(responses, response => response.Dispose());
        }

        var saved = await ReadAsync<ProductResponse>(admin, HttpMethod.Get, detail);
        Assert.NotEqual(product.RowVersion, saved.RowVersion);
        Assert.Contains(saved.Name, new[] { request.Name + " Thứ nhất", request.Name + " Thứ hai" });
        Assert.Equal(lastPurchasePrice, saved.LastPurchasePrice);
    }

    [CatalogSqlFact]
    public async Task CatalogKeepsHistoryAndBothDebtDirectionsIndependentInSqlServer()
    {
        using var fixture = await OpenFixtureAsync();
        using var admin = fixture.Client("admin");
        var marker = Marker();
        var partnerGroup = await CreateItemAsync(admin, "partner-groups", new(marker, "Đối tác thử"));
        var phone = "090" + Random.Shared.Next(1000000, 10000000).ToString(CultureInfo.InvariantCulture);
        var partner = await ReadAsync<PartnerResponse>(admin, HttpMethod.Post, Partners, HttpStatusCode.Created,
            new PartnerRequest(marker, "Đối tác Nguyễn " + marker, "Nguyễn", phone,
                "Địa chỉ thử", "Miền Tây", partnerGroup.Id, true, true, true));
        Assert.True(partner.IsCustomer && partner.IsSupplier);
        foreach (var term in new[] { marker, "Đối tác Nguyễn " + marker, phone })
        {
            var filter = $"{Partners}?partnerRole=both&search={Uri.EscapeDataString(term)}";
            var page = await ReadAsync<PagedResult<PartnerResponse>>(admin, HttpMethod.Get, filter);
            Assert.Contains(page.Items, item => item.Id == partner.Id);
        }

        var warehouse = await CreateItemAsync(admin, "warehouses", new(marker, "Kho thử mặc định", IsDefault: true));
        Assert.True(warehouse.IsDefault);
        await ExpectStatusAsync(admin, HttpMethod.Patch, $"warehouses/{warehouse.Id}/status", HttpStatusCode.Conflict,
            new CatalogStatusRequest(false, warehouse.RowVersion));
        await ExpectFieldAsync(admin, HttpMethod.Post, "warehouses", HttpStatusCode.Conflict, "code",
            new CatalogItemRequest(warehouse.Code, "Kho trùng thử"));
        var cash = await CreateItemAsync(admin, "cash-accounts", new(marker + "-CA", "Tiền mặt thử", Method: 1));
        var bank = await CreateItemAsync(admin, "cash-accounts", new(marker + "-BK", "Ngân hàng thử", Method: 2));
        Assert.Equal((short)1, cash.Method);
        Assert.Equal((short)2, bank.Method);
        Assert.NotEqual(cash.Id, bank.Id);

        var unit = await CreateItemAsync(admin, "units", new(marker, "Chai thử"));
        var carton = await CreateItemAsync(admin, "units", new(marker + "-TH", "Thùng thử"));
        var group = await CreateItemAsync(admin, "product-groups", new(marker, "Nhóm thử"));
        var request = new ProductRequest(marker, "Hàng hóa thử", group.Id, null, unit.Id, 10m, null, 0m, true, null,
            [new(unit.Id, 1m, null), new(carton.Id, 12m, null)]);
        var product = await ReadAsync<ProductResponse>(admin, HttpMethod.Post, Products, HttpStatusCode.Created, request);
        var lineId = await SeedHistoryAsync(fixture, partner, warehouse, product, carton, marker);

        await ExpectStatusAsync(admin, HttpMethod.Patch, $"{Products}/{product.Id}", HttpStatusCode.Conflict,
            request with { RowVersion = product.RowVersion, Units = [request.Units[0], new(carton.Id, 13m, null)] });
        var stopped = await ReadAsync<PartnerResponse>(admin, HttpMethod.Patch, $"{Partners}/{partner.Id}/status",
            body: new CatalogStatusRequest(false, partner.RowVersion));
        Assert.False(stopped.IsActive);
        var productStopped = await ReadAsync<ProductResponse>(admin, HttpMethod.Patch, $"{Products}/{product.Id}/status",
            body: new CatalogStatusRequest(false, product.RowVersion));
        Assert.False(productStopped.IsActive);
        var groupStopped = await ReadAsync<CatalogItem>(admin, HttpMethod.Patch, $"product-groups/{group.Id}/status",
            body: new CatalogStatusRequest(false, group.RowVersion));
        Assert.False(groupStopped.IsActive);
        Assert.Equal(group.Id, (await ReadAsync<ProductResponse>(admin, HttpMethod.Get, $"{Products}/{product.Id}")).GroupId);

        var replacement = await CreateItemAsync(admin, "warehouses", new(marker + "-2", "Kho thay thế", IsDefault: true));
        Assert.True(replacement.IsDefault);
        var previousDefault = await ReadAsync<CatalogItem>(admin, HttpMethod.Get, $"warehouses/{warehouse.Id}");
        Assert.False(previousDefault.IsDefault);
        Assert.NotEqual(warehouse.RowVersion, previousDefault.RowVersion);
        var warehouseStopped = await ReadAsync<CatalogItem>(admin, HttpMethod.Patch, $"warehouses/{warehouse.Id}/status",
            body: new CatalogStatusRequest(false, previousDefault.RowVersion));
        Assert.False(warehouseStopped.IsActive);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var line = await db.DocumentLines.AsNoTracking().SingleAsync(item => item.Id == lineId);
        Assert.Equal(12m, line.FactorSnapshot);
        Assert.Equal(24m, line.QuantityBase);
        Assert.Equal(warehouse.Id, line.WarehouseId);
        var debts = await db.DebtItems.AsNoTracking().Where(item => item.PartnerId == partner.Id)
            .OrderBy(item => item.Direction).ToListAsync();
        Assert.Collection(debts,
            ar => { Assert.Equal(1, ar.Direction); Assert.Equal(100m, ar.OutstandingAmount); },
            ap => { Assert.Equal(2, ap.Direction); Assert.Equal(70m, ap.OutstandingAmount); });
    }

    private static async Task<long> SeedHistoryAsync(CatalogFactory fixture, PartnerResponse partner,
        CatalogItem warehouse, ProductResponse product, CatalogItem carton, string marker)
    {
        // SQL-only historical fixtures verify catalog guards independently of the future posting workflows.
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var store = await db.Stores.SingleAsync();
        var businessDate = new DateOnly(2026, 12, 21);
        var posted = new DateTime(2026, 12, 21, 2, 0, 0, DateTimeKind.Utc);
        Document Document(short type, decimal total) => new()
        {
            StoreId = store.Id, DocType = type, Number = $"{marker}-{type}", Status = 1, BusinessDate = businessDate,
            PartnerId = partner.Id, PartnerNameSnapshot = partner.FullName, CreatedBy = fixture.ActorId,
            PostedBy = fixture.ActorId, PostedAtUtc = posted, Subtotal = total, Total = total
        };
        var sale = Document(1, 100m);
        var purchase = Document(2, 70m);
        db.Documents.AddRange(sale, purchase);
        await db.SaveChangesAsync();
        var line = new DocumentLine
        {
            StoreId = store.Id, DocumentId = sale.Id, LineNo = 1, ProductId = product.Id, WarehouseId = warehouse.Id,
            UnitId = carton.Id, ProductNameSnapshot = product.Name, ProductCodeSnapshot = product.Code,
            UnitNameSnapshot = carton.Name, QuantityEntered = 2m, FactorSnapshot = 12m, QuantityBase = 24m,
            UnitPrice = 50m, GrossAmount = 100m, NetAmount = 100m
        };
        DebtItem Debt(Document document, short direction) => new()
        {
            StoreId = store.Id, PartnerId = partner.Id, Direction = direction, SourceDocumentId = document.Id,
            IssueDate = businessDate, OriginalAmount = document.Total, OutstandingAmount = document.Total
        };
        db.DocumentLines.Add(line);
        db.DebtItems.AddRange(Debt(sale, 1), Debt(purchase, 2));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return line.Id;
    }

    private static string Marker() => "T06-" + Guid.NewGuid().ToString("N")[..12];

    private static Task<CatalogItem> CreateItemAsync(HttpClient client, string route, CatalogItemRequest request) =>
        ReadAsync<CatalogItem>(client, HttpMethod.Post, route, HttpStatusCode.Created, request);

    private static async Task<CatalogFactory> OpenFixtureAsync()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(CatalogSqlFactAttribute.ConnectionVariable))
        {
            TrustServerCertificate = false, PersistSecurityInfo = false
        };
        if (connection.Encrypt == SqlConnectionEncryptOption.Optional)
            connection.Encrypt = SqlConnectionEncryptOption.Mandatory;
        Assert.StartsWith("SalesManagement_T04_T06_", connection.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(connection.AttachDBFilename);

        await using var sql = new SqlConnection(connection.ConnectionString);
        await sql.OpenAsync();
        Assert.Equal(connection.InitialCatalog, sql.Database, ignoreCase: true);
        await using var command = sql.CreateCommand();
        command.CommandText = "SELECT Id FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive = 1;";
        var id = Assert.IsType<long>(await command.ExecuteScalarAsync());
        return new CatalogFactory(connection.ConnectionString, id);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string route, object? body = null)
    {
        using var request = new HttpRequestMessage(method, route);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static async Task ExpectStatusAsync(HttpClient client, HttpMethod method, string route, HttpStatusCode status, object? body = null)
    {
        using var response = await SendAsync(client, method, route, body);
        Assert.Equal(status, response.StatusCode);
    }

    private static async Task ExpectFieldAsync(HttpClient client, HttpMethod method, string route, HttpStatusCode status,
        string field, object body)
    {
        var problem = await ReadAsync<JsonElement>(client, method, route, status, body);
        Assert.True(problem.GetProperty("fieldErrors").TryGetProperty(field, out var messages));
        Assert.NotEmpty(messages.EnumerateArray());
    }

    private static async Task<T> ReadAsync<T>(HttpClient client, HttpMethod method, string route,
        HttpStatusCode status = HttpStatusCode.OK, object? body = null)
    {
        using var response = await SendAsync(client, method, route, body);
        Assert.Equal(status, response.StatusCode);
        return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());
    }

    private sealed class CatalogFactory(string connection, long actorId) : WebApplicationFactory<Program>
    {
        public long ActorId => actorId;

        public HttpClient Client(string? caller = null)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = Endpoint });
            if (caller is not null)
                client.DefaultRequestHeaders.Add("X-Test-Catalog-Caller", caller);
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging => logging.AddFilter<EventLogLoggerProvider>(_ => false));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:SalesManagement"] = connection }));
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(new TestActor(actorId));
                services.AddAuthentication("CatalogTest").AddScheme<AuthenticationSchemeOptions, CatalogAuthHandler>("CatalogTest", null);
            });
        }
    }

    private sealed record TestActor(long Id);

    private sealed class CatalogAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder, TestActor actor) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Catalog-Caller", out var caller))
                return Task.FromResult(AuthenticateResult.NoResult());
            var role = caller.ToString();
            string[] permissions = role switch
            {
                "admin" => ["CatalogRead", "CatalogWrite", "CostRead"],
                "write" => ["CatalogRead", "CatalogWrite"],
                "read" or "change-password" => ["CatalogRead"],
                _ => []
            };
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, actor.Id.ToString(CultureInfo.InvariantCulture)),
                new("sub", actor.Id.ToString(CultureInfo.InvariantCulture)),
                new("pwd_change", role == "change-password" ? "true" : "false")
            };
            claims.AddRange(permissions.Select(permission => new Claim("perm", permission)));
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}

internal sealed class CatalogSqlFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION";

    public CatalogSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} for catalog tests on the dedicated SQL Server fixture.";
    }
}
