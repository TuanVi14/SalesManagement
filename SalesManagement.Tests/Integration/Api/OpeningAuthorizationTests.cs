using System.Net;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesManagement.Contracts.Opening;
using SalesManagement.Contracts.Imports;

namespace SalesManagement.Tests.Integration.Api;

[Collection("Shared T07/T08 posting SQL fixture")]
public sealed class OpeningAuthorizationTests
{
    [OpeningFileSqlFact]
    public async Task ResponseLostAfterOpeningCommitCanBeRecoveredWithoutDuplicateEffects()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningFileSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", connection.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(connection.AttachDBFilename);
        await using var sql = new SqlConnection(connection.ConnectionString);
        await sql.OpenAsync();
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = "SELECT Id FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive=1";
        var admin = Assert.IsType<long>(await cmd.ExecuteScalarAsync());
        var accountCode = "QA-" + Guid.NewGuid().ToString("N")[..14];
        cmd.CommandText = """
            INSERT dbo.CashAccounts (StoreId,Code,Name,Method,IsActive)
            OUTPUT inserted.Id
            SELECT Id,@code,N'Quỹ mất phản hồi',1,1 FROM dbo.Stores;
            """;
        cmd.Parameters.AddWithValue("@code", accountCode);
        var accountId = Assert.IsType<long>(await cmd.ExecuteScalarAsync());
        using var factory = new FixtureFactory(connection.ConnectionString);
        using var normal = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        normal.DefaultRequestHeaders.Add("X-Qa-Caller", "opening");
        normal.DefaultRequestHeaders.Add("X-Qa-Actor", admin.ToString());
        var input = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), null,
            [new OpeningLineRequest(OpeningKind.Cash, CashAccountId: accountId, ValueVnd: 150_000)]);
        using var previewResponse = await normal.PostAsJsonAsync("/api/v1/opening-batches", input);
        Assert.Equal(HttpStatusCode.Created, previewResponse.StatusCode);
        var preview = Assert.IsType<OpeningPreviewResponse>(await previewResponse.Content.ReadFromJsonAsync<OpeningPreviewResponse>());
        var batch = Assert.IsType<OpeningBatchResponse>(preview.Batch);
        var key = Guid.NewGuid().ToString("D");
        var post = new OpeningPostRequest(batch.RowVersion);
        using var losing = new HttpClient(new DropResponseHandler(factory.Server.CreateHandler())) { BaseAddress = new Uri("https://localhost") };
        losing.DefaultRequestHeaders.Add("X-Qa-Caller", "opening");
        losing.DefaultRequestHeaders.Add("X-Qa-Actor", admin.ToString());
        losing.DefaultRequestHeaders.Add("Idempotency-Key", key);
        await Assert.ThrowsAsync<HttpRequestException>(() => losing.PostAsJsonAsync($"/api/v1/opening-batches/{batch.Id}/post", post));
        cmd.Parameters.Clear();
        cmd.CommandText = """
            SELECT (SELECT COUNT(*) FROM dbo.CashMovements WHERE CashAccountId=@account),
                   (SELECT BalanceVnd FROM dbo.CashBalances WHERE CashAccountId=@account),
                   (SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType=N'OpeningBatch' AND EntityId=@batch AND Action=N'OpeningPosted');
            """;
        cmd.Parameters.AddWithValue("@account", accountId);
        cmd.Parameters.AddWithValue("@batch", batch.Id);
        async Task<(int Count, decimal Balance, int Audit)> State()
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            return (reader.GetInt32(0), reader.GetDecimal(1), reader.GetInt32(2));
        }
        var committed = await State();
        Assert.Equal((1, 150_000m, 1), committed);
        var status = await normal.GetFromJsonAsync<OpeningBatchResponse>($"/api/v1/opening-batches/{batch.Id}");
        Assert.NotNull(status);
        Assert.Equal(1, status.Status);
        normal.DefaultRequestHeaders.Add("Idempotency-Key", key);
        using var retry = await normal.PostAsJsonAsync($"/api/v1/opening-batches/{batch.Id}/post", post);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(batch.Id, Assert.IsType<OpeningBatchResponse>(await retry.Content.ReadFromJsonAsync<OpeningBatchResponse>()).Id);
        Assert.Equal(committed, await State());
        using var mismatch = await normal.PostAsJsonAsync($"/api/v1/opening-batches/{batch.Id}/post",
            new OpeningPostRequest(new byte[8]));
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(committed, await State());
    }

    private sealed class DropResponseHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var response = await base.SendAsync(request, cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            throw new HttpRequestException("Simulated lost response after server commit.");
        }
    }

    [Fact]
    public async Task CatalogWriterWithoutOpeningPermissionIsForbidden()
    {
        using var factory = new FixtureFactory("");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Qa-Caller", "catalog");
        using var response = await client.GetAsync("/api/v1/opening-batches");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/imports")]
    [InlineData("/api/v1/imports/1/commit")]
    public async Task CatalogReaderCannotCommitOrUpload(string path)
    {
        using var factory = new FixtureFactory("");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Qa-Caller", "read");
        using var response = await client.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [OpeningFileSqlFact]
    public async Task OpeningPermissionWithoutAdminAndFileRowValidationAreEnforced()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningFileSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", connection.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(connection.AttachDBFilename);
        await using var sql = new SqlConnection(connection.ConnectionString);
        await sql.OpenAsync();
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = "SELECT Id FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive=1";
        var admin = Assert.IsType<long>(await cmd.ExecuteScalarAsync());
        using var factory = new FixtureFactory(connection.ConnectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Qa-Caller", "opening");
        client.DefaultRequestHeaders.Add("X-Qa-Actor", "0");
        var input = new OpeningPreviewRequest(new DateOnly(2026, 12, 20), null,
            [new OpeningLineRequest(OpeningKind.Cash, CashAccountId: 1, ValueVnd: 1)]);
        using var denied = await client.PostAsJsonAsync("/api/v1/opening-batches", input);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        client.DefaultRequestHeaders.Remove("X-Qa-Actor");
        client.DefaultRequestHeaders.Add("X-Qa-Actor", admin.ToString());
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent("2026-12-20"), "businessDate");
        var csv = "kind,productCode,warehouseCode,unitCode,quantityEntered,partnerCode,cashAccountCode,valueVnd,dueDate,sourceRef\r\nCash,,,,,,UNKNOWN,100,,\r\n";
        multipart.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "opening.csv");
        using var response = await client.PostAsync("/api/v1/opening-batches/file", multipart);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preview = Assert.IsType<OpeningPreviewResponse>(await response.Content.ReadFromJsonAsync<OpeningPreviewResponse>());
        Assert.Null(preview.Batch);
        Assert.Contains(Assert.Single(preview.Lines).Errors, error => error.Field == "cashAccountCode");
        Assert.Equal("UNKNOWN", Assert.Single(preview.Lines).OriginalFields!["cashAccountCode"]);

        var accountCode = "QA-" + Guid.NewGuid().ToString("N")[..14];
        cmd.CommandText = """
            INSERT dbo.CashAccounts (StoreId,Code,Name,Method,IsActive)
            SELECT Id,@code,N'Quỹ kiểm thử HTTP',1,1 FROM dbo.Stores;
            """;
        cmd.Parameters.AddWithValue("@code", accountCode);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        client.DefaultRequestHeaders.Remove("Idempotency-Key");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var mixedFile = new MultipartFormDataContent();
        mixedFile.Add(new StringContent("2026-12-20"), "businessDate");
        var mixedCsv = "kind,productCode,warehouseCode,unitCode,quantityEntered,partnerCode,cashAccountCode,valueVnd,dueDate,sourceRef\r\n"
            + $"Cash,,,,,,{accountCode},100,,\r\nCash,,,,,,UNKNOWN,200,,\r\n";
        mixedFile.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(mixedCsv)), "file", "mixed.csv");
        using var mixedResponse = await client.PostAsync("/api/v1/opening-batches/file", mixedFile);
        Assert.Equal(HttpStatusCode.OK, mixedResponse.StatusCode);
        var mixed = Assert.IsType<OpeningPreviewResponse>(await mixedResponse.Content.ReadFromJsonAsync<OpeningPreviewResponse>());
        Assert.Null(mixed.Batch);
        Assert.Equal(1, mixed.Totals.ValidCount);
        Assert.Equal(1, mixed.Totals.ErrorCount);
        Assert.Empty(mixed.Lines[0].Errors);
        Assert.Contains(mixed.Lines[1].Errors, error => error.Field == "cashAccountCode");
        client.DefaultRequestHeaders.Remove("Idempotency-Key");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var validFile = new MultipartFormDataContent();
        validFile.Add(new StringContent("2026-12-20"), "businessDate");
        var validCsv = "kind,productCode,warehouseCode,unitCode,quantityEntered,partnerCode,cashAccountCode,valueVnd,dueDate,sourceRef\r\n"
            + $"Cash,,,,,, {accountCode} ,100,,\r\n";
        validFile.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(validCsv)), "file", "opening.csv");
        using var validResponse = await client.PostAsync("/api/v1/opening-batches/file", validFile);
        Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);
        var valid = Assert.IsType<OpeningPreviewResponse>(await validResponse.Content.ReadFromJsonAsync<OpeningPreviewResponse>());
        var batch = Assert.IsType<OpeningBatchResponse>(valid.Batch);
        Assert.Equal(" " + accountCode + " ", Assert.Single(valid.Lines).OriginalFields!["cashAccountCode"]);
        using var newFactory = new FixtureFactory(connection.ConnectionString);
        using var newClient = newFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        newClient.DefaultRequestHeaders.Add("X-Qa-Caller", "opening");
        newClient.DefaultRequestHeaders.Add("X-Qa-Actor", admin.ToString());
        var restored = await newClient.GetFromJsonAsync<OpeningBatchResponse>($"/api/v1/opening-batches/{batch.Id}");
        Assert.NotNull(restored);
        Assert.Equal(" " + accountCode + " ", Assert.Single(restored.PreviewLines!).OriginalFields!["cashAccountCode"]);
    }

    [OpeningFileSqlFact]
    public async Task CatalogUploadAcceptsCsvAndXlsxOverHttp()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(OpeningFileSqlFactAttribute.Variable))
        {
            TrustServerCertificate = false, Encrypt = SqlConnectionEncryptOption.Mandatory
        };
        Assert.StartsWith("SalesManagement_T04_T07_", connection.InitialCatalog, StringComparison.Ordinal);
        Assert.Empty(connection.AttachDBFilename);
        await using var sql = new SqlConnection(connection.ConnectionString);
        await sql.OpenAsync();
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = "SELECT Id FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive=1";
        var admin = Assert.IsType<long>(await cmd.ExecuteScalarAsync());
        using var factory = new FixtureFactory(connection.ConnectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Qa-Caller", "catalog");
        client.DefaultRequestHeaders.Add("X-Qa-Actor", admin.ToString());
        var csvCode = "CSV" + Guid.NewGuid().ToString("N")[..12];
        var xlsxCode = "XLS" + Guid.NewGuid().ToString("N")[..12];
        foreach (var (name, payload, expected) in new[]
        {
            ("catalog.csv", Encoding.UTF8.GetBytes($"code,name\r\n{csvCode},Chai mẫu\r\n"), csvCode),
            ("catalog.xlsx", XlsxUnits(xlsxCode), xlsxCode)
        })
        {
            using var upload = new MultipartFormDataContent();
            upload.Add(new StringContent("units"), "kind");
            upload.Add(new ByteArrayContent(payload), "file", name);
            using var response = await client.PostAsync("/api/v1/imports", upload);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = Assert.IsType<ImportResult>(await response.Content.ReadFromJsonAsync<ImportResult>());
            Assert.Equal(1, result.ValidRows);
            Assert.Equal(expected, Assert.Single(result.Rows).Original["code"]);
            Assert.Equal("Chai mẫu", Assert.Single(result.Rows).Original["name"]);
            if (name == "catalog.csv")
            {
                var key = Guid.NewGuid().ToString("D");
                HttpRequestMessage Commit()
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/imports/{result.Id}/commit");
                    request.Headers.Add("Idempotency-Key", key);
                    request.Content = JsonContent.Create(new ImportCommitRequest(result.RowVersion));
                    return request;
                }
                using var requestOne = Commit();
                using var requestTwo = Commit();
                var responses = await Task.WhenAll(client.SendAsync(requestOne), client.SendAsync(requestTwo));
                try
                {
                    Assert.All(responses, item => Assert.Equal(HttpStatusCode.OK, item.StatusCode));
                    var first = Assert.IsType<ImportResult>(await responses[0].Content.ReadFromJsonAsync<ImportResult>());
                    var second = Assert.IsType<ImportResult>(await responses[1].Content.ReadFromJsonAsync<ImportResult>());
                    Assert.Equal(first.Id, second.Id);
                    Assert.Equal("committed", first.Status);
                }
                finally
                {
                    Array.ForEach(responses, item => item.Dispose());
                }
                using var retryRequest = Commit();
                using var retry = await client.SendAsync(retryRequest);
                Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
                Assert.Equal(result.Id, Assert.IsType<ImportResult>(await retry.Content.ReadFromJsonAsync<ImportResult>()).Id);
                cmd.Parameters.Clear();
                cmd.CommandText = "SELECT COUNT(*) FROM dbo.Units WHERE Code=@code";
                cmd.Parameters.AddWithValue("@code", csvCode);
                Assert.Equal(1, Assert.IsType<int>(await cmd.ExecuteScalarAsync()));
            }
            else
            {
                var key = Guid.NewGuid().ToString("D");
                HttpRequestMessage Commit()
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/imports/{result.Id}/commit");
                    request.Headers.Add("Idempotency-Key", key);
                    request.Content = JsonContent.Create(new ImportCommitRequest(result.RowVersion));
                    return request;
                }
                // Simulate a response lost after the server has completed the commit.
                using (var originalRequest = Commit())
                using (var discardedResponse = await client.SendAsync(originalRequest, HttpCompletionOption.ResponseHeadersRead))
                {
                    Assert.Equal(HttpStatusCode.OK, discardedResponse.StatusCode);
                }
                using var retryRequest = Commit();
                using var retry = await client.SendAsync(retryRequest);
                Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
                var replay = Assert.IsType<ImportResult>(await retry.Content.ReadFromJsonAsync<ImportResult>());
                Assert.Equal(result.Id, replay.Id);
                Assert.Equal("committed", replay.Status);
                cmd.Parameters.Clear();
                cmd.CommandText = "SELECT COUNT(*) FROM dbo.Units WHERE Code=@code";
                cmd.Parameters.AddWithValue("@code", xlsxCode);
                Assert.Equal(1, Assert.IsType<int>(await cmd.ExecuteScalarAsync()));
            }
        }
    }

    private static byte[] XlsxUnits(string code)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string path, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(text);
            }
            Add("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            Add("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\"/></Relationships>");
            Add("xl/worksheets/sheet1.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>code</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>name</t></is></c></row><row r=\"5\"><c r=\"A5\" t=\"inlineStr\"><is><t>" + code + "</t></is></c><c r=\"B5\" t=\"inlineStr\"><is><t>Chai mẫu</t></is></c></row></sheetData></worksheet>");
        }
        return output.ToArray();
    }

    private sealed class FixtureFactory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:SalesManagement"] = connection }));
            builder.ConfigureServices(services =>
                services.AddAuthentication("Qa").AddScheme<AuthenticationSchemeOptions, QaHandler>("Qa", null));
        }
    }

    private sealed class QaHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Qa-Caller", out var caller))
                return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, Request.Headers["X-Qa-Actor"].FirstOrDefault() ?? "0"),
                new("pwd_change", "false"),
                new("perm", caller == "opening" ? "OpeningPost" : caller == "read" ? "CatalogRead" : "CatalogWrite")
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }

    [Theory]
    [InlineData("/api/v1/opening-batches")]
    [InlineData("/api/v1/opening-batches/1")]
    [InlineData("/api/v1/opening-batches/1/reconciliation")]
    public async Task AnonymousOpeningReadsAreRejected(string path)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/opening-batches")]
    [InlineData("/api/v1/opening-batches/file")]
    [InlineData("/api/v1/opening-batches/1/post")]
    [InlineData("/api/v1/imports")]
    [InlineData("/api/v1/imports/1/commit")]
    public async Task AnonymousWritesAreRejected(string path)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using var response = await client.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

internal sealed class OpeningFileSqlFactAttribute : FactAttribute
{
    public const string Variable = "SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION";
    public OpeningFileSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} for the isolated SQL fixture.";
    }
}
