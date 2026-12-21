using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Imports;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Imports;

public sealed class ImportService(AppDbContext db, CatalogService catalog, PostingTransaction posting, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Dictionary<string, string[]> Columns = new(StringComparer.Ordinal)
    {
        ["units"] = ["code", "name"],
        ["product-groups"] = ["code", "name", "parentCode"],
        ["partner-groups"] = ["code", "name"],
        ["products"] = ["code", "name", "groupCode", "type", "baseUnitCode", "barcode", "defaultSalePrice", "minStockBase"],
        ["product-units"] = ["productCode", "unitCode", "factorToBase", "barcode"],
        ["partners"] = ["code", "fullName", "shortName", "phone", "address", "region", "groupCode", "isCustomer", "isSupplier"],
        ["warehouses"] = ["code", "name", "isDefault"],
        ["cash-accounts"] = ["code", "name", "method"]
    };

    private static short KindCode(string kind) => kind switch
    {
        "products" => 1, "product-groups" or "partner-groups" => 2,
        "units" or "product-units" => 3, "partners" => 4,
        "warehouses" => 5, "cash-accounts" => 6, _ => throw new OperationFailure(422, "invalid_kind", "kind")
    };

    private async Task<Store> StoreAsync(CancellationToken ct) =>
        await AdministrationStore.FindAsync(db, ct) ?? throw new OperationFailure(503, "single_store_required");

    public async Task<ImportResult> CreateAsync(string kind, string sourceHash,
        IReadOnlyList<IReadOnlyList<string>> input, long actor, CancellationToken ct)
    {
        var kindCode = KindCode(kind);
        if (input.Count < 2 || !Columns[kind].SequenceEqual(input[0], StringComparer.Ordinal))
            throw new OperationFailure(422, "invalid_columns", "file");
        var source = new List<ImportRowResult>();
        for (var index = 1; index < input.Count; index++)
        {
            var values = input[index];
            if (values.All(string.IsNullOrWhiteSpace)) continue;
            if (values.Count > Columns[kind].Length)
                throw new OperationFailure(422, "invalid_columns", "file");
            var original = Columns[kind].Select((name, column) => new
                { name, value = column < values.Count ? values[column] : "" })
                .ToDictionary(x => x.name, x => x.value, StringComparer.Ordinal);
            source.Add(new(index + 1, original, original.ToDictionary(x => x.Key, x => x.Value.Trim()), []));
        }
        if (source.Count == 0) throw new OperationFailure(422, "empty_file", "file");
        var store = await StoreAsync(ct);
        var validated = await ValidateAsync(kind, source, store.Id, ct);
        return await posting.ExecuteWriteAsync(async () =>
        {
            var batch = new ImportBatch
            {
                StoreId = store.Id, Kind = kindCode, SourceHash = sourceHash, CreatedBy = actor,
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Status = 0
            };
            db.ImportBatches.Add(batch);
            await db.SaveChangesAsync(ct);
            foreach (var row in validated)
                db.ImportRows.Add(new ImportRow { BatchId = batch.Id, RowNo = row.RowNo,
                    Payload = JsonSerializer.Serialize(new Payload(kind, row), Json),
                    ErrorCode = row.Errors.FirstOrDefault()?.Code });
            await db.SaveChangesAsync(ct);
            return Result(batch, kind, validated);
        }, ct);
    }

    public async Task<PagedResult<ImportResult>> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        var store = await StoreAsync(ct);
        var query = db.ImportBatches.AsNoTracking().Where(x => x.StoreId == store.Id);
        var count = await query.LongCountAsync(ct);
        var batches = await query.OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var results = new List<ImportResult>();
        foreach (var batch in batches)
        {
            var rows = db.ImportRows.AsNoTracking().Where(x => x.BatchId == batch.Id);
            var first = await rows.OrderBy(x => x.RowNo).Select(x => x.Payload).FirstOrDefaultAsync(ct);
            if (first is null) throw new OperationFailure(503, "import_invalid");
            var payload = JsonSerializer.Deserialize<Payload>(first, Json) ?? throw new OperationFailure(503, "import_invalid");
            var total = await rows.CountAsync(ct);
            var failed = await rows.CountAsync(x => x.ErrorCode != null, ct);
            var duplicate = await rows.CountAsync(x => x.ErrorCode == "duplicate", ct);
            results.Add(new ImportResult(batch.Id, payload.Kind, batch.Status == 2 ? "committed" : "preview",
                batch.RowVersion, total, total - failed, failed, duplicate, total - failed, 0, []));
        }
        return new PagedResult<ImportResult>(results, page, pageSize, count);
    }

    public async Task<ImportResult> GetAsync(long id, CancellationToken ct)
    {
        var store = await StoreAsync(ct);
        var batch = await db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.StoreId == store.Id, ct)
            ?? throw new OperationFailure(404, "import_not_found");
        var payloads = await ReadPayloadsAsync(id, ct);
        if (payloads.Count == 0) throw new OperationFailure(503, "import_invalid");
        return Result(batch, payloads[0].Kind, payloads.Select(x => x.Row).ToList());
    }

    public async Task<ImportResult> CommitAsync(long id, ImportCommitRequest request, Guid key, long actor, CancellationToken ct)
    {
        var store = await StoreAsync(ct);
        return await posting.ExecuteAsync(store.Id, actor, "import.commit", key, new { id, request.RowVersion },
            async token =>
            {
                var batch = await db.ImportBatches.SingleOrDefaultAsync(x => x.Id == id && x.StoreId == store.Id, token)
                    ?? throw new OperationFailure(404, "import_not_found");
                if (batch.Status == 2) throw new OperationFailure(409, "import_already_committed");
                if (request.RowVersion is not { Length: 8 } || !request.RowVersion.SequenceEqual(batch.RowVersion))
                    throw new OperationFailure(409, "stale_row_version", "rowVersion");
                db.Entry(batch).Property(x => x.RowVersion).OriginalValue = request.RowVersion;
                var payloads = await ReadPayloadsAsync(id, token);
                if (payloads.Count == 0 || payloads.Any(x => x.Kind != payloads[0].Kind))
                    throw new OperationFailure(422, "import_invalid");
                var kind = payloads[0].Kind;
                var rows = await ValidateAsync(kind, payloads.Select(x => x.Row).ToList(), store.Id, token);
                if (rows.Any(x => x.Errors.Count > 0)) throw new OperationFailure(409, "import_validation_changed");
                foreach (var row in rows)
                    await SaveRowAsync(kind, row.Normalized, store.Id, actor, token);
                batch.Status = 2;
                batch.CommittedAtUtc = clock.GetUtcNow().UtcDateTime;
                await db.SaveChangesAsync(token);
                return Result(batch, kind, rows);
            }, ct, resultRef: x => x.Id.ToString(CultureInfo.InvariantCulture));
    }

    private async Task<List<Payload>> ReadPayloadsAsync(long batchId, CancellationToken ct)
    {
        var data = await db.ImportRows.AsNoTracking().Where(x => x.BatchId == batchId)
            .OrderBy(x => x.RowNo).Select(x => x.Payload).ToListAsync(ct);
        return data.Select(x => JsonSerializer.Deserialize<Payload>(x, Json)
            ?? throw new OperationFailure(503, "import_invalid")).ToList();
    }

    private sealed record Payload(string Kind, ImportRowResult Row);

    private static ImportResult Result(ImportBatch batch, string kind, IReadOnlyList<ImportRowResult> rows) =>
        new(batch.Id, kind, batch.Status == 2 ? "committed" : "preview", batch.RowVersion,
            rows.Count, rows.Count(x => x.Errors.Count == 0), rows.Count(x => x.Errors.Count != 0),
            rows.Count(x => x.Errors.Any(e => e.Code == "duplicate")), rows.Count(x => x.Errors.Count == 0),
            0, rows);

    private async Task<List<ImportRowResult>> ValidateAsync(string kind, IReadOnlyList<ImportRowResult> source,
        long storeId, CancellationToken ct)
    {
        var output = new List<ImportRowResult>(source.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var barcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var defaultWarehouseSeen = false;
        foreach (var sourceRow in source)
        {
            ct.ThrowIfCancellationRequested();
            var values = sourceRow.Original.ToDictionary(x => x.Key, x => x.Value.Trim(), StringComparer.Ordinal);
            var errors = new List<ImportError>();
            string V(string field) => values.GetValueOrDefault(field, "");
            void Invalid(string field, string code) => errors.Add(new(field, code));
            void Required(string field, int max)
            {
                if (V(field).Length == 0) Invalid(field, "required");
                else if (V(field).Length > max) Invalid(field, "too_long");
            }
            foreach (var field in values)
                if (field.Value.Length > 500) Invalid(field.Key, "too_long");
            var keyField = kind == "product-units" ? "productCode" : "code";
            Required(keyField, 50);
            var key = kind == "product-units" ? V("productCode") + "\u001f" + V("unitCode") : V(keyField);
            if (!seen.Add(key)) Invalid(keyField, "duplicate");
            if (kind != "product-units") Required(kind == "partners" ? "fullName" : "name", 250);
            var code = V(keyField);
            var duplicate = kind switch
            {
                "units" => await db.Units.AnyAsync(x => EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                "product-groups" => await db.ProductGroups.AnyAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                "partner-groups" => await db.PartnerGroups.AnyAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                "products" => await db.Products.AnyAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                "partners" => await db.Partners.AnyAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                "warehouses" => await db.Warehouses.AnyAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                "cash-accounts" => await db.CashAccounts.AnyAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code, ct),
                _ => false
            };
            if (duplicate) Invalid(keyField, "duplicate");
            if (kind is "products" or "product-units")
            {
                var unitField = kind == "products" ? "baseUnitCode" : "unitCode";
                Required(unitField, 50);
                var unitCode = V(unitField);
                var barcode = V("barcode");
                var groupCode = V("groupCode");
                if (!await db.Units.AnyAsync(x => EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == unitCode && x.IsActive, ct))
                    Invalid(unitField, "invalid_unit");
                if (barcode.Length > 100) Invalid("barcode", "too_long");
                if (barcode.Length != 0 && (!barcodes.Add(barcode) || await db.ProductUnits.AnyAsync(
                    x => x.StoreId == storeId && EF.Functions.Collate(x.Barcode!, "Vietnamese_100_CI_AS") == barcode, ct)))
                    Invalid("barcode", "duplicate");
                if (kind == "products")
                {
                    foreach (var field in new[] { "defaultSalePrice", "minStockBase" })
                        if (!Amount(V(field), out _)) Invalid(field, "invalid_decimal");
                    if (V("type").Length > 100) Invalid("type", "too_long");
                    if (groupCode.Length != 0 && !await db.ProductGroups.AnyAsync(
                        x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == groupCode && x.IsActive, ct))
                        Invalid("groupCode", "invalid_group");
                }
                else
                {
                    if (!Amount(V("factorToBase"), out var factor) || factor == 0) Invalid("factorToBase", "invalid_decimal");
                    var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(
                        x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == code && x.IsActive, ct);
                    if (product is null) Invalid("productCode", "invalid_product");
                    else if (await (from pu in db.ProductUnits join u in db.Units on pu.UnitId equals u.Id
                        where pu.ProductId == product.Id && EF.Functions.Collate(u.Code, "Vietnamese_100_CI_AS") == unitCode select pu.Id).AnyAsync(ct))
                        Invalid("unitCode", "duplicate");
                }
            }
            if (kind == "partners")
            {
                var groupCode = V("groupCode");
                if (!bool.TryParse(V("isCustomer"), out var customer)) Invalid("isCustomer", "invalid_boolean");
                if (!bool.TryParse(V("isSupplier"), out var supplier)) Invalid("isSupplier", "invalid_boolean");
                if (!customer && !supplier) Invalid("isCustomer", "role_required");
                if (groupCode.Length != 0 && !await db.PartnerGroups.AnyAsync(
                    x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == groupCode && x.IsActive, ct))
                    Invalid("groupCode", "invalid_group");
                if (V("shortName").Length > 100) Invalid("shortName", "too_long");
                if (V("phone").Length > 30) Invalid("phone", "too_long");
                if (V("region").Length > 250) Invalid("region", "too_long");
            }
            var parentCode = V("parentCode");
            if (kind == "product-groups" && parentCode.Length != 0 && !await db.ProductGroups.AnyAsync(
                x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == parentCode && x.IsActive, ct)) Invalid("parentCode", "invalid_group");
            if (kind == "warehouses")
            {
                if (!bool.TryParse(V("isDefault"), out var isDefault)) Invalid("isDefault", "invalid_boolean");
                else if (isDefault && defaultWarehouseSeen) Invalid("isDefault", "duplicate");
                else if (isDefault) defaultWarehouseSeen = true;
            }
            if (kind == "cash-accounts" && V("method") is not ("1" or "2")) Invalid("method", "invalid_method");
            output.Add(sourceRow with { Normalized = values, Errors = errors });
        }
        return output;
    }

    private static bool Amount(string value, out decimal amount) =>
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)
        && QuantityConversion.FitsCatalogDecimal(amount);

    private async Task SaveRowAsync(string kind, IReadOnlyDictionary<string, string> v, long storeId, long actor, CancellationToken ct)
    {
        string? O(string key) => v[key].Length == 0 ? null : v[key];
        if (kind == "products")
        {
            var unit = await db.Units.SingleAsync(x => EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == v["baseUnitCode"] && x.IsActive, ct);
            var group = O("groupCode") is { } groupCode ? await db.ProductGroups.Where(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == groupCode)
                .Select(x => (long?)x.Id).SingleAsync(ct) : null;
            await catalog.SaveProductAsync(null, new ProductRequest(v["code"], v["name"], group, O("type"), unit.Id,
                decimal.Parse(v["defaultSalePrice"], CultureInfo.InvariantCulture), null,
                decimal.Parse(v["minStockBase"], CultureInfo.InvariantCulture), true, null,
                [new(unit.Id, 1m, O("barcode"))]), actor, false, ct);
        }
        else if (kind == "product-units")
        {
            var product = await db.Products.AsNoTracking().SingleAsync(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == v["productCode"] && x.IsActive, ct);
            var unit = await db.Units.SingleAsync(x => EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == v["unitCode"] && x.IsActive, ct);
            var current = await catalog.GetProductAsync(product.Id, false, ct);
            await catalog.SaveProductAsync(product.Id, new ProductRequest(current.Code, current.Name, current.GroupId,
                current.Type, current.BaseUnitId, current.DefaultSalePrice, null, current.MinStockBase, current.IsActive,
                current.RowVersion, [.. current.Units, new(unit.Id, decimal.Parse(v["factorToBase"], CultureInfo.InvariantCulture), O("barcode"))]),
                actor, false, ct);
        }
        else if (kind == "partners")
        {
            var group = O("groupCode") is { } groupCode ? await db.PartnerGroups.Where(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == groupCode)
                .Select(x => (long?)x.Id).SingleAsync(ct) : null;
            await catalog.SavePartnerAsync(null, new PartnerRequest(v["code"], v["fullName"], O("shortName"), O("phone"),
                O("address"), O("region"), group, bool.Parse(v["isCustomer"]), bool.Parse(v["isSupplier"]), true), actor, ct);
        }
        else
        {
            var parent = kind == "product-groups" && O("parentCode") is { } parentCode
                ? await db.ProductGroups.Where(x => x.StoreId == storeId && EF.Functions.Collate(x.Code, "Vietnamese_100_CI_AS") == parentCode).Select(x => (long?)x.Id).SingleAsync(ct)
                : null;
            var method = kind == "cash-accounts" ? short.Parse(v["method"], CultureInfo.InvariantCulture) : (short?)null;
            var isDefault = kind == "warehouses" && bool.Parse(v["isDefault"]);
            await catalog.SaveItemAsync(kind, null, new CatalogItemRequest(v["code"], v["name"],
                ParentId: parent, IsDefault: isDefault, Method: method), actor, ct);
        }
    }
}
