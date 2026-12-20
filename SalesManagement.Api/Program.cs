using System.Net;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using SalesManagement.Api.Administration;
using SalesManagement.Api.Authentication;
using SalesManagement.Infrastructure;
using SalesManagement.Infrastructure.Administration;

const string bootstrapArgument = "--bootstrap-admin";
var bootstrapAdmin = args.Contains(bootstrapArgument, StringComparer.Ordinal);
var hostArguments = args.Where(argument => argument != bootstrapArgument).ToArray();
var builder = WebApplication.CreateBuilder(hostArguments);

builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddSalesManagementInfrastructure(builder.Configuration);
builder.Services.AddSalesManagementAuthentication();
builder.Services.AddSalesManagementAdministration();

var app = builder.Build();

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

public partial class Program { }
