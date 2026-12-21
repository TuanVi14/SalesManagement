using System.Data;
using System.Diagnostics;
using System.Linq.Expressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Catalog;

public sealed partial class CatalogService(AppDbContext db, TimeProvider clock)
{
    private const string SearchCollation = "Vietnamese_100_CI_AS";

    public async Task<PagedResult<CatalogItem>> ListItemsAsync(string resource, CatalogQuery filter, CancellationToken ct)
    {
        var store = await RequireStoreAsync(ct);
        var rows = Items(resource, store);
        if (Clean(filter.Search) is { } search)
            rows = rows.Where(item => EF.Functions.Collate(item.Code, SearchCollation).Contains(search) ||
                                      EF.Functions.Collate(item.Name, SearchCollation).Contains(search));
        if (filter.IsActive is { } active)
            rows = rows.Where(item => item.IsActive == active);
        return await ReadPageAsync(rows, filter, item => item.Id, item => item.Code, item => item.Name, ct);
    }

    public async Task<CatalogItem> GetItemAsync(string resource, long id, CancellationToken ct) =>
        await Items(resource, await RequireStoreAsync(ct)).SingleOrDefaultAsync(item => item.Id == id, ct)
        ?? throw new CatalogFailure(404, "catalog_not_found");

    public Task<CatalogItem> SaveItemAsync(string resource, long? id, CatalogItemRequest request, long userId, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var store = await RequireStoreAsync(ct);
            var savedId = resource switch
            {
                "units" => await SaveItemAsync<Unit>(store, id, request, userId, ct),
                "product-groups" => await SaveItemAsync<ProductGroup>(store, id, request, userId, ct),
                "partner-groups" => await SaveItemAsync<PartnerGroup>(store, id, request, userId, ct),
                "warehouses" => await SaveItemAsync<Warehouse>(store, id, request, userId, ct),
                "cash-accounts" => await SaveItemAsync<CashAccount>(store, id, request, userId, ct),
                _ => throw new CatalogFailure(404, "catalog_not_found")
            };
            await AuditAsync(store.Id, userId, id.HasValue ? "CatalogUpdated" : "CatalogCreated", resource, savedId, ct);
            return await Items(resource, store).SingleAsync(x => x.Id == savedId, ct);
        }, ct);

    public Task<CatalogItem> SetItemStatusAsync(string resource, long id, CatalogStatusRequest request, long userId, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var store = await RequireStoreAsync(ct);
            switch (resource)
            {
                case "units": await SetStatusAsync<Unit>(store, id, request, userId, ct); break;
                case "product-groups": await SetStatusAsync<ProductGroup>(store, id, request, userId, ct); break;
                case "partner-groups": await SetStatusAsync<PartnerGroup>(store, id, request, userId, ct); break;
                case "warehouses": await SetStatusAsync<Warehouse>(store, id, request, userId, ct); break;
                case "cash-accounts": await SetStatusAsync<CashAccount>(store, id, request, userId, ct); break;
                default: throw new CatalogFailure(404, "catalog_not_found");
            }
            await AuditAsync(store.Id, userId, StatusAction(request), resource, id, ct);
            return await Items(resource, store).SingleAsync(x => x.Id == id, ct);
        }, ct);

    private IQueryable<CatalogItem> Items(string resource, Store store) => resource switch
    {
        "units" => db.Units.AsNoTracking().Select(x => new CatalogItem
            { Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, RowVersion = x.RowVersion }),
        "product-groups" => db.ProductGroups.AsNoTracking().Where(x => x.StoreId == store.Id)
            .Select(x => new CatalogItem
                { Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, RowVersion = x.RowVersion, ParentId = x.ParentId }),
        "partner-groups" => db.PartnerGroups.AsNoTracking().Where(x => x.StoreId == store.Id)
            .Select(x => new CatalogItem
                { Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, RowVersion = x.RowVersion }),
        "warehouses" => db.Warehouses.AsNoTracking().Where(x => x.StoreId == store.Id)
            .Select(x => new CatalogItem
                { Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, RowVersion = x.RowVersion,
                    IsDefault = store.DefaultWarehouseId == x.Id }),
        "cash-accounts" => db.CashAccounts.AsNoTracking().Where(x => x.StoreId == store.Id)
            .Select(x => new CatalogItem
                { Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, RowVersion = x.RowVersion, Method = x.Method }),
        _ => throw new CatalogFailure(404, "catalog_not_found")
    };

    private async Task<long> SaveItemAsync<TEntity>(Store store, long? id, CatalogItemRequest request, long userId, CancellationToken ct)
        where TEntity : class, new()
    {
        var code = Required(request.Code, 50, "code");
        var name = Required(request.Name, 250, "name");
        var scope = Scope<TEntity>(store.Id);
        var entity = id is { } key ? await FindAsync(scope, key, ct) : new TEntity();
        var entry = db.Entry(entity);
        if (id.HasValue)
            CheckVersion(entry, request.RowVersion);
        await CheckCodeAsync(scope, id, code, ct);

        await CheckItemStatusAsync<TEntity>(store, id, request.IsActive, ct);
        if (entity is ProductGroup group)
        {
            var parentId = request.ParentId;
            var visited = new HashSet<long>();
            if (id is { } groupId)
                visited.Add(groupId);
            while (parentId is { } parent)
            {
                if (!visited.Add(parent))
                    throw Invalid("parentId", "product_group_cycle");
                var groupParent = await db.ProductGroups.AsNoTracking()
                    .SingleOrDefaultAsync(x => x.StoreId == store.Id && x.Id == parent, ct)
                    ?? throw Invalid("parentId", "invalid_product_group");
                parentId = groupParent.ParentId;
            }
            group.ParentId = request.ParentId;
        }
        if (entity is CashAccount account)
        {
            if (request.Method is not (1 or 2))
                throw Invalid("method", "invalid_cash_method");
            if (id.HasValue && account.Method != request.Method &&
                (await db.Payments.AnyAsync(x => x.StoreId == store.Id && x.CashAccountId == id, ct)
                 || await db.OpeningLines.AnyAsync(x => x.StoreId == store.Id && x.CashAccountId == id, ct)
                 || await db.CashMovements.AnyAsync(x => x.StoreId == store.Id && x.CashAccountId == id, ct)))
                throw Conflict("cash_method_in_use", "method");
            account.Method = request.Method.Value;
        }
        if (entity is Warehouse && request.IsDefault && !request.IsActive)
            throw Invalid("isDefault", "default_warehouse_must_be_active");

        entry.Property<string>("Code").CurrentValue = code;
        entry.Property<string>("Name").CurrentValue = name;
        entry.Property<bool>("IsActive").CurrentValue = request.IsActive;
        Stamp(entry, store.Id, userId, !id.HasValue);
        await db.SaveChangesAsync(ct);

        var savedId = entry.Property<long>("Id").CurrentValue;
        if (entity is Warehouse && request.IsDefault && store.DefaultWarehouseId != savedId)
        {
            if (store.DefaultWarehouseId is { } previousId)
            {
                var formerDefault = await FindAsync(Scope<Warehouse>(store.Id), previousId, ct);
                Stamp(db.Entry(formerDefault), store.Id, userId, false);
            }
            db.Stores.Attach(store);
            store.DefaultWarehouseId = savedId;
            store.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
            store.UpdatedByUserId = userId;
            await db.SaveChangesAsync(ct);
        }

        return savedId;
    }

    private async Task SetStatusAsync<TEntity>(Store store, long id, CatalogStatusRequest request, long userId, CancellationToken ct)
        where TEntity : class
    {
        var entity = await FindAsync(Scope<TEntity>(store.Id), id, ct);
        var entry = db.Entry(entity);
        CheckVersion(entry, request.RowVersion);
        await CheckItemStatusAsync<TEntity>(store, id, request.IsActive, ct);
        entry.Property<bool>("IsActive").CurrentValue = request.IsActive;
        Stamp(entry, store.Id, userId, false);
        await db.SaveChangesAsync(ct);
    }

    private async Task CheckItemStatusAsync<TEntity>(Store store, long? id, bool isActive, CancellationToken ct)
    {
        if (isActive || !id.HasValue)
            return;

        if (typeof(TEntity) == typeof(Warehouse) && store.DefaultWarehouseId == id)
            throw Conflict("default_warehouse_in_use", "isActive");
        if (typeof(TEntity) == typeof(Unit) &&
            (await db.Products.AnyAsync(x => x.IsActive && x.BaseUnitId == id, ct)
             || await db.ProductUnits.AnyAsync(x => x.IsActive && x.UnitId == id &&
                 db.Products.Any(p => p.Id == x.ProductId && p.IsActive), ct)))
            throw Conflict("unit_in_use", "isActive");
    }

    private IQueryable<TEntity> Scope<TEntity>(long storeId) where TEntity : class =>
        typeof(TEntity) == typeof(Unit) ? db.Set<TEntity>() :
        db.Set<TEntity>().Where(x => EF.Property<long>(x, "StoreId") == storeId);

    private async Task<Store> RequireStoreAsync(CancellationToken ct) =>
        await AdministrationStore.FindAsync(db, ct) ?? throw new CatalogFailure(503, "single_store_required");

    private static string StatusAction(CatalogStatusRequest request) =>
        request.IsActive ? "CatalogActivated" : "CatalogDeactivated";

    private Task AuditAsync(long storeId, long actorId, string action, string resource, long id, CancellationToken ct)
    {
        var correlationId = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId)
            ? traceId : Guid.NewGuid();
        db.AuditLogs.Add(AdministrationAudit.Create(storeId, actorId, action, resource, id, correlationId,
            clock.GetUtcNow().UtcDateTime));
        return db.SaveChangesAsync(ct);
    }

    private static async Task<TEntity> FindAsync<TEntity>(IQueryable<TEntity> query, long id, CancellationToken ct)
        where TEntity : class =>
        await query.SingleOrDefaultAsync(x => EF.Property<long>(x, "Id") == id, ct)
            ?? throw new CatalogFailure(404, "catalog_not_found");

    private static Task CheckCodeAsync<TEntity>(IQueryable<TEntity> scope, long? id, string code, CancellationToken ct)
        where TEntity : class =>
        EnsureUniqueCodeAsync(scope.AnyAsync(x => EF.Property<long>(x, "Id") != id &&
            EF.Functions.Collate(EF.Property<string>(x, "Code"), SearchCollation) == code, ct));

    private static async Task EnsureUniqueCodeAsync(Task<bool> duplicate)
    {
        if (await duplicate)
            throw Conflict("duplicate_code", "code");
    }

    private static void CheckVersion<TEntity>(EntityEntry<TEntity> entry, byte[]? expected) where TEntity : class
    {
        if (expected is not { Length: 8 })
            throw Invalid("rowVersion", "invalid_row_version");

        var version = entry.Property<byte[]>("RowVersion");
        if (!expected.AsSpan().SequenceEqual(version.CurrentValue))
            throw Conflict("stale_row_version", "rowVersion");
        version.OriginalValue = expected;
    }

    private void Stamp<TEntity>(EntityEntry<TEntity> entry, long storeId, long userId, bool isNew) where TEntity : class
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (isNew)
        {
            if (entry.Entity is not Unit)
                entry.Property<long>("StoreId").CurrentValue = storeId;
            entry.Property<DateTime>("CreatedAtUtc").CurrentValue = now;
            entry.Property<long?>("CreatedByUserId").CurrentValue = userId;
            entry.State = EntityState.Added;
            return;
        }

        var updatedAt = entry.Property<DateTime?>("UpdatedAtUtc");
        updatedAt.CurrentValue = now;
        updatedAt.IsModified = true;
        entry.Property<long?>("UpdatedByUserId").CurrentValue = userId;
    }

    private async Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        try
        {
            if (db.Database.CurrentTransaction is not null)
                return await action();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            // Settings and catalog writes share the store and audit foreign keys.
            await AdministrationStore.AcquireWriteLockAsync(db, ct);
            var result = await action();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict("stale_row_version", "rowVersion");
        }
        catch (Exception exception) when (UnderlyingSqlError(exception) is { } sql)
        {
            throw SqlFailure(sql);
        }
    }

    internal static SqlException? UnderlyingSqlError(Exception? exception) => exception switch
    {
        SqlException sql => sql,
        DbUpdateException or InvalidOperationException => UnderlyingSqlError(exception.InnerException),
        _ => null
    };

    private static CatalogFailure SqlFailure(SqlException exception) => exception.Number switch
    {
        2601 or 2627 when exception.Message.Contains("UX_ProductUnits_StoreBarcode", StringComparison.Ordinal) =>
            Conflict("duplicate_barcode", "barcode"),
        2601 or 2627 when exception.Message.Contains("UQ_ProductUnits_ProductUnit", StringComparison.Ordinal) =>
            Conflict("duplicate_unit", "unitId"),
        2601 or 2627 => Conflict("duplicate_code", "code"),
        547 or 1205 or 1222 or 51040 => new CatalogFailure(409, "catalog_conflict"),
        _ => new CatalogFailure(503, "catalog_storage_unavailable")
    };

    private static IQueryable<T> ApplyPage<T>(IQueryable<T> query, CatalogQuery filter,
        Expression<Func<T, long>> id, Expression<Func<T, string>> code, Expression<Func<T, string>> name)
    {
        if (filter.Sort == "id")
            return (filter.Descending ? query.OrderByDescending(id) : query.OrderBy(id))
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize);

        var key = filter.Sort == "name" ? name : code;
        return (filter.Descending ? query.OrderByDescending(key) : query.OrderBy(key)).ThenBy(id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize);
    }

    private static async Task<PagedResult<T>> ReadPageAsync<T>(IQueryable<T> query, CatalogQuery filter,
        Expression<Func<T, long>> id, Expression<Func<T, string>> code, Expression<Func<T, string>> name, CancellationToken ct)
    {
        var count = await query.LongCountAsync(ct);
        var items = await ApplyPage(query, filter, id, code, name).ToListAsync(ct);
        return new PagedResult<T>(items, filter.Page, filter.PageSize, count);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Required(string? value, int length, string field) =>
        Optional(value, length, field) ?? throw Invalid(field, "required");

    private static string? Optional(string? value, int length, string field)
    {
        var trimmed = Clean(value);
        return trimmed?.Length > length ? throw Invalid(field, "value_too_long") : trimmed;
    }

    private static CatalogFailure Invalid(string field, string code) => new(422, code, field);
    private static CatalogFailure Conflict(string code, string field) => new(409, code, field);
}

public sealed class CatalogFailure(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;
}
