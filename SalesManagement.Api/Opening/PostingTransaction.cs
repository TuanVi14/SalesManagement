using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Catalog;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Opening;

public sealed class PostingTransaction(AppDbContext db, TimeProvider clock)
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<T> ExecuteAsync<T>(long storeId, long userId, string operation, Guid key, object payload,
        Func<CancellationToken, Task<T>> write, CancellationToken ct,
        Func<T, string?>? resultRef = null, Func<T, int>? statusCode = null)
    {
        if (key == Guid.Empty)
            throw new OperationFailure(422, "idempotency_key_required", "idempotencyKey");

        var requestHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions)));
        return await ExecuteWriteAsync(async () =>
        {
            var saved = await db.IdempotencyRequests.AsNoTracking().SingleOrDefaultAsync(
                x => x.StoreId == storeId && x.UserId == userId && x.Operation == operation && x.Key == key, ct);
            if (saved is not null)
            {
                if (!string.Equals(saved.RequestHash, requestHash, StringComparison.Ordinal))
                    throw new OperationFailure(409, "IDEMPOTENCY_MISMATCH");
                return JsonSerializer.Deserialize<T>(saved.ResultJson ?? string.Empty, JsonOptions)
                    ?? throw new OperationFailure(503, "idempotency_result_unavailable");
            }

            var result = await write(ct);
            db.IdempotencyRequests.Add(new IdempotencyRequest
            {
                StoreId = storeId,
                UserId = userId,
                Operation = operation,
                Key = key,
                RequestHash = requestHash,
                StatusCode = statusCode?.Invoke(result) ?? 200,
                ResultRef = resultRef?.Invoke(result),
                ResultJson = JsonSerializer.Serialize(result, JsonOptions),
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime
            });
            await db.SaveChangesAsync(ct);
            return result;
        }, ct);
    }

    public async Task<T> ExecuteWriteAsync<T>(Func<Task<T>> write, CancellationToken ct)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await AdministrationStore.AcquireWriteLockAsync(db, ct);
            var result = await write();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new OperationFailure(409, "stale_row_version", "expectedVersion");
        }
        catch (Exception error) when (CatalogService.UnderlyingSqlError(error) is { } sql)
        {
            throw sql.Number switch
            {
                1205 or 1222 or 51040 => new OperationFailure(409, "operation_concurrent"),
                2601 or 2627 => new OperationFailure(409, "operation_duplicate"),
                547 => new OperationFailure(409, "operation_reference_conflict"),
                515 or 8115 or 8152 or 2628 => new OperationFailure(422, "operation_value_out_of_range"),
                _ => new OperationFailure(503, "operation_storage_unavailable")
            };
        }
    }
}

public sealed class OperationFailure(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;
}
