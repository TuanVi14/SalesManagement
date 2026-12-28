using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Opening;

namespace SalesManagement.Api.Payments;

[ApiController]
[Route("api/v1/reports")]
public sealed class PaymentReportsController(PaymentReports reports) : ControllerBase
{
    [Authorize(Policy = "DebtReadAll")]
    [HttpGet("debt-summary")]
    public Task<IActionResult> DebtSummary([FromQuery] DateOnly fromDate, [FromQuery] DateOnly toDate,
        [FromQuery, Range(1, long.MaxValue)] long? partnerId, [FromQuery, Range(1, 2)] short? direction,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async () => Ok(await reports.DebtSummaryAsync(fromDate, toDate, partnerId, direction, page, pageSize, ct)));

    [Authorize(Policy = "DebtReadAll")]
    [HttpGet("debt-ledger")]
    public Task<IActionResult> DebtLedger([FromQuery] DateOnly fromDate, [FromQuery] DateOnly toDate,
        [FromQuery, Range(1, 2)] short direction, [FromQuery, Range(1, long.MaxValue)] long? partnerId,
        [FromQuery, Range(1, long.MaxValue)] long? debtItemId,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async () => Ok(await reports.DebtLedgerAsync(fromDate, toDate, partnerId, direction, debtItemId, page, pageSize, ct)));

    [Authorize(Policy = "CashReport")]
    [HttpGet("cash-ledger")]
    public Task<IActionResult> CashLedger([FromQuery] DateOnly fromDate, [FromQuery] DateOnly toDate,
        [FromQuery, Range(1, long.MaxValue)] long? cashAccountId, [FromQuery, Range(1, 2)] short? method,
        [FromQuery, Range(1, 8)] short? purpose, [FromQuery, Range(1, long.MaxValue)] long? partnerId,
        [FromQuery, StringLength(250)] string? search,
        [FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 200)] int pageSize = 50,
        CancellationToken ct = default) =>
        ExecuteAsync(async () => Ok(await reports.CashLedgerAsync(fromDate, toDate, cashAccountId, method, purpose, partnerId,
            search, page, pageSize, ct)));

    private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (OperationFailure failure)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = failure.Code };
            if (failure.Field is { } field)
                extensions["fieldErrors"] = new Dictionary<string, string[]> { [field] = [failure.Code] };
            return Problem(statusCode: failure.Status, extensions: extensions);
        }
        catch (Exception error) when (CatalogService.UnderlyingSqlError(error) is not null)
        {
            return Problem(statusCode: 503, extensions: new Dictionary<string, object?> { ["code"] = "operation_storage_unavailable" });
        }
    }
}
