using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SalesManagement.Infrastructure.Administration;

public static class AdministrationRegistration
{
    public static IServiceCollection AddSalesManagementAdministration(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services.AddScoped<AdministrationService>();
    }
}
