using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Opening;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Imports;

[ApiController]
[Route("api/v1/opening-batches/file")]
[Authorize(Policy = "OpeningPost")]
public sealed class OpeningFileController(AppDbContext db, OpeningService opening) : ControllerBase
{
    private static readonly string[] Columns = ["kind", "productCode", "warehouseCode", "unitCode",
        "quantityEntered", "partnerCode", "cashAccountCode", "valueVnd", "dueDate", "sourceRef"];

    [HttpPost]
    [RequestSizeLimit(ImportFileReader.MaxFileBytes + 65536)]
    public async Task<IActionResult> Preview([FromForm] string businessDate, [FromForm] string? note,
        [FromForm] IFormFile file, CancellationToken ct)
    {
        try
        {
            if (!long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor))
                throw new OperationFailure(401, "invalid_session");
            var isAdmin = await (from user in db.Users
                join assignment in db.UserRoles on user.Id equals assignment.UserId
                join role in db.Roles on assignment.RoleId equals role.Id
                where user.Id == actor && user.IsActive && !user.MustChangePassword && role.Code == "Admin"
                select user.Id).AnyAsync(ct);
            if (!isAdmin) throw new OperationFailure(403, "opening_admin_required");
            var keyValue = Request.Headers["Idempotency-Key"];
            if (keyValue.Count != 1 || !Guid.TryParseExact(keyValue[0], "D", out var key) || key == Guid.Empty)
                throw new OperationFailure(422, "idempotency_key_required", "idempotencyKey");
            if (!DateOnly.TryParseExact(businessDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)) throw new OperationFailure(422, "invalid_date", "businessDate");
            if (file is null || file.Length is <= 0 or > ImportFileReader.MaxFileBytes)
                throw new OperationFailure(422, "invalid_file", "file");
            await using var stream = file.OpenReadStream();
            var rows = await ImportFileReader.ReadAsync(stream, ct);
            if (rows.Count is < 2 or > 1001 || !Columns.SequenceEqual(rows[0], StringComparer.Ordinal))
                throw new OperationFailure(422, "invalid_columns", "file");
            var store = await AdministrationStore.FindAsync(db, ct) ?? throw new OperationFailure(503, "single_store_required");
            var inputs = new List<OpeningLineRequest>();
            var errors = new List<OpeningPreviewLine>();
            var originalFields = new List<IReadOnlyDictionary<string, string>>();
            var rowNumbers = new List<int>();
            for (var index = 1; index < rows.Count; index++)
            {
                var row = rows[index];
                if (row.All(string.IsNullOrWhiteSpace)) continue;
                if (row.Count > Columns.Length) throw new OperationFailure(422, "invalid_columns", "file");
                var original = Columns.Select((column, position) => new
                    { column, value = position < row.Count ? row[position] : "" })
                    .ToDictionary(x => x.column, x => x.value, StringComparer.Ordinal);
                originalFields.Add(original);
                rowNumbers.Add(index + 1);
                string Value(int column) => column < row.Count ? row[column].Trim() : "";
                var problems = new List<OpeningLineError>();
                if (!Enum.TryParse<OpeningKind>(Value(0), true, out var kind) || !Enum.IsDefined(kind))
                    problems.Add(new("kind", "invalid_kind"));
                var productCode = Value(1);
                var warehouseCode = Value(2);
                var unitCode = Value(3);
                var partnerCode = Value(5);
                var accountCode = Value(6);
                var product = productCode.Length == 0 ? null : await db.Products.AsNoTracking()
                    .Where(x => x.StoreId == store.Id && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == productCode)
                    .Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
                var warehouse = warehouseCode.Length == 0 ? null : await db.Warehouses.AsNoTracking()
                    .Where(x => x.StoreId == store.Id && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == warehouseCode)
                    .Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
                var unit = unitCode.Length == 0 ? null : await db.Units.AsNoTracking()
                    .Where(x => EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == unitCode)
                    .Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
                var partner = partnerCode.Length == 0 ? null : await db.Partners.AsNoTracking()
                    .Where(x => x.StoreId == store.Id && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == partnerCode)
                    .Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
                var account = accountCode.Length == 0 ? null : await db.CashAccounts.AsNoTracking()
                    .Where(x => x.StoreId == store.Id && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == accountCode)
                    .Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
                if (productCode.Length > 0 && product is null) problems.Add(new("productCode", "not_found"));
                if (warehouseCode.Length > 0 && warehouse is null) problems.Add(new("warehouseCode", "not_found"));
                if (unitCode.Length > 0 && unit is null) problems.Add(new("unitCode", "not_found"));
                if (partnerCode.Length > 0 && partner is null) problems.Add(new("partnerCode", "not_found"));
                if (accountCode.Length > 0 && account is null) problems.Add(new("cashAccountCode", "not_found"));
                decimal? quantity = null;
                if (Value(4).Length != 0)
                {
                    if (decimal.TryParse(Value(4), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)) quantity = parsed;
                    else problems.Add(new("quantityEntered", "invalid_decimal"));
                }
                if (!decimal.TryParse(Value(7), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                    problems.Add(new("valueVnd", "invalid_decimal"));
                DateOnly? due = null;
                if (Value(8).Length != 0)
                {
                    if (DateOnly.TryParseExact(Value(8), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) due = parsed;
                    else problems.Add(new("dueDate", "invalid_date"));
                }
                var line = new OpeningLineRequest(kind, product, warehouse, unit, quantity, partner, account,
                    value, due, Value(9).Length == 0 ? null : Value(9));
                inputs.Add(line);
                errors.Add(new(index + 1, line, null, null, problems, original));
            }
            if (inputs.Count == 0) throw new OperationFailure(422, "empty_file", "file");
            if (errors.Any(x => x.Errors.Count > 0))
            {
                var validIndices = Enumerable.Range(0, errors.Count).Where(i => errors[i].Errors.Count == 0).ToArray();
                if (validIndices.Length > 0)
                {
                    var validated = await opening.ValidateOnlyAsync(date, validIndices.Select(i => inputs[i]).ToArray(), actor, ct);
                    for (var i = 0; i < validIndices.Length; i++)
                    {
                        var position = validIndices[i];
                        errors[position] = validated[i] with
                        {
                            RowNumber = rowNumbers[position],
                            OriginalFields = originalFields[position]
                        };
                    }
                }
                var normalized = errors.Where(x => x.Normalized is not null).Select(x => x.Normalized!).ToArray();
                var totals = new OpeningTotals(errors.Count, normalized.Length, errors.Count - normalized.Length,
                    normalized.Sum(x => x.QuantityBase ?? 0),
                    normalized.Where(x => x.Kind == OpeningKind.Stock).Sum(x => x.ValueVnd),
                    normalized.Where(x => x.Kind == OpeningKind.Receivable).Sum(x => x.ValueVnd),
                    normalized.Where(x => x.Kind == OpeningKind.Payable).Sum(x => x.ValueVnd),
                    normalized.Where(x => x.Kind == OpeningKind.Cash).Sum(x => x.ValueVnd));
                return Ok(new OpeningPreviewResponse(null, errors, totals));
            }
            return Ok(await opening.PreviewAsync(new OpeningPreviewRequest(date, note, inputs), actor, key, ct, originalFields, rowNumbers));
        }
        catch (InvalidDataException) { return Problem(statusCode: 422, title: "Tệp không hợp lệ."); }
        catch (System.Xml.XmlException) { return Problem(statusCode: 422, title: "Tệp không hợp lệ."); }
        catch (OperationFailure error)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
            if (error.Field is { } field) extensions["fieldErrors"] = new Dictionary<string, string[]> { [field] = [error.Code] };
            return Problem(statusCode: error.Status, extensions: extensions);
        }
    }
}
