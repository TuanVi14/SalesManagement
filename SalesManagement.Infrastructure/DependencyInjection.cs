using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Infrastructure;

public static class DependencyInjection
{
    internal const string ConnectionName = "SalesManagement";

    public static IServiceCollection AddSalesManagementInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString(ConnectionName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                options.UseSqlServer();
                return;
            }

            var sqlOptions = new SqlConnectionStringBuilder(connectionString)
            {
                PersistSecurityInfo = false,
                TrustServerCertificate = false
            };
            if (sqlOptions.Encrypt == SqlConnectionEncryptOption.Optional)
            {
                sqlOptions.Encrypt = SqlConnectionEncryptOption.Mandatory;
            }

            options.UseSqlServer(sqlOptions.ConnectionString);
        });

        services.AddHealthChecks().AddCheck<DatabaseReadinessCheck>(
            "sql-server",
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"],
            timeout: TimeSpan.FromSeconds(5));

        return services;
    }
}
