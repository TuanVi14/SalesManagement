using System.Net;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting.WindowsServices;
using SalesManagement.Api.Administration;
using SalesManagement.Api.Authentication;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Imports;
using SalesManagement.Api.Opening;
using SalesManagement.Api.Payments;
using SalesManagement.Api.Purchasing;
using SalesManagement.Api.Returning;
using SalesManagement.Api.Selling;
using SalesManagement.Infrastructure;
using SalesManagement.Infrastructure.Administration;

const string bootstrapArgument = "--bootstrap-admin";
var bootstrapAdmin = args.Contains(bootstrapArgument, StringComparer.Ordinal);
var hostArguments = args.Where(argument => argument != bootstrapArgument).ToArray();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = hostArguments,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null
});

if (builder.Environment.IsEnvironment("Deployment"))
{
    var deploymentConfig = builder.Configuration["DeploymentConfig"];
    if (string.IsNullOrWhiteSpace(deploymentConfig) || !Path.IsPathFullyQualified(deploymentConfig))
        throw new InvalidOperationException("Deployment requires an absolute DeploymentConfig path.");

    builder.Configuration.AddJsonFile(deploymentConfig, optional: false, reloadOnChange: false);
    var configuredHosts = builder.Configuration["AllowedHosts"]?
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var kestrel = builder.Configuration.GetSection("Kestrel");
    var endpoints = kestrel.GetSection("Endpoints").GetChildren().ToArray();
    var defaultCertificate = kestrel.GetSection("Certificates:Default");
    if (configuredHosts is not { Length: > 0 } || configuredHosts.Any(host => host.Contains('*')) ||
        endpoints.Length == 0 || endpoints.Any(endpoint => !IsDeploymentEndpoint(endpoint, defaultCertificate)))
    {
        throw new InvalidOperationException("Deployment requires explicit AllowedHosts, HTTPS endpoints and TLS certificates.");
    }
}

builder.Services.AddWindowsService(options => options.ServiceName = "SalesManagementApi");

builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddSalesManagementInfrastructure(builder.Configuration);
builder.Services.AddSalesManagementAuthentication();
builder.Services.AddSalesManagementAdministration();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<PostingTransaction>();
builder.Services.AddScoped<OpeningService>();
builder.Services.AddScoped<PurchasingService>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<ReturnsService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<PaymentQueries>();
builder.Services.AddScoped<PaymentReports>();

var app = builder.Build();

if (app.Environment.IsEnvironment("Deployment") && !app.Services.GetRequiredService<AccessTokens>().IsConfigured)
    throw new InvalidOperationException("Deployment requires a valid authentication signing key.");

if (bootstrapAdmin)
{
    Environment.ExitCode = await AdminBootstrap.RunAsync(app.Services);
    return;
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    var healthPath = path == "/health/live" || path == "/health/ready";
    var source = context.Connection.RemoteIpAddress;
    var localHealth = healthPath && (source is null || IPAddress.IsLoopback(
        source.IsIPv4MappedToIPv6 ? source.MapToIPv4() : source));
    if (!context.Request.IsHttps && !localHealth)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "HTTPS is required.")
            .ExecuteAsync(context);
        return;
    }

    await next(context);
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
}).AllowAnonymous();
app.MapControllers();

app.Run();

static bool IsDeploymentEndpoint(IConfigurationSection endpoint, IConfigurationSection defaultCertificate)
{
    if (!Uri.TryCreate(endpoint["Url"], UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        return false;

    var endpointCertificate = endpoint.GetSection("Certificate");
    var certificate = endpointCertificate.Exists() ? endpointCertificate : defaultCertificate;
    return (!string.IsNullOrWhiteSpace(certificate["Path"]) || !string.IsNullOrWhiteSpace(certificate["Subject"])) &&
        !certificate.GetValue<bool>("AllowInvalid");
}

public partial class Program { }
