using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Api;

public sealed class HealthEndpointTests
{
    [Theory]
    [InlineData("", "/health/live", HttpStatusCode.OK, "Healthy")]
    [InlineData("", "/health/ready", HttpStatusCode.ServiceUnavailable, "Unhealthy")]
    [InlineData("invalid connection string", "/health/live", HttpStatusCode.OK, "Healthy")]
    [InlineData("invalid connection string", "/health/ready", HttpStatusCode.ServiceUnavailable, "Unhealthy")]
    public async Task HandlesUnavailableDatabaseConfiguration(
        string connectionString, string path, HttpStatusCode expected, string expectedBody)
    {
        using var factory = new ConfiguredApiFactory(connectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        using var response = await client.GetAsync(path);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expectedBody, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void DatabaseOptionsRequireTlsAndCertificateValidation()
    {
        using var factory = new ConfiguredApiFactory(
            "Server=localhost;Database=ModelOnly;Integrated Security=True;Encrypt=False;TrustServerCertificate=True;Persist Security Info=True");
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var options = new SqlConnectionStringBuilder(context.Database.GetConnectionString());

        Assert.Equal(SqlConnectionEncryptOption.Mandatory, options.Encrypt);
        Assert.False(options.TrustServerCertificate);
        Assert.False(options.PersistSecurityInfo);
    }

    private sealed class ConfiguredApiFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SalesManagement"] = connectionString
                }));
        }
    }
}
