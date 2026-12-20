using SalesManagement.Infrastructure.Administration;

namespace SalesManagement.Api.Administration;

public static class AdminBootstrap
{
    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var username = Environment.GetEnvironmentVariable("Auth__BootstrapUsername");
        var displayName = Environment.GetEnvironmentVariable("Auth__BootstrapDisplayName");
        var password = Environment.GetEnvironmentVariable("Auth__BootstrapPassword");
        var storeName = Environment.GetEnvironmentVariable("Auth__BootstrapStoreName");
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(displayName)
            || string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Admin bootstrap requires the username, display name and password environment variables.");
            return 2;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var administration = scope.ServiceProvider.GetRequiredService<AdministrationService>();
            await administration.BootstrapAdminAsync(username, displayName, password, storeName, cancellationToken);
            Console.WriteLine("Administrator created. Change the initial password after signing in.");
            return 0;
        }
        catch (AdministrationException exception)
        {
            Console.Error.WriteLine("Admin bootstrap did not complete ({0}).", exception.Code);
            return 1;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            Console.Error.WriteLine("Admin bootstrap did not complete because a server dependency failed.");
            return 1;
        }
    }
}
