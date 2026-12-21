using Microsoft.EntityFrameworkCore;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Infrastructure.Administration;

public static class AdministrationAudit
{
    public static AuditLog Create(
        long storeId, long? actorId, string action, string entityType, long? entityId,
        Guid correlationId, DateTime occurredAtUtc, string? reason = null, string? changeSummary = null) =>
        new()
        {
            StoreId = storeId, UserId = actorId, Action = action, EntityType = entityType,
            EntityId = entityId, CorrelationId = correlationId, OccurredAtUtc = occurredAtUtc,
            Reason = reason, ChangeSummary = changeSummary
        };
}

public static class AdministrationStore
{
    public static Task AcquireWriteLockAsync(AppDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'SalesManagement.Administration',
                @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 5000;
            IF @result < 0 THROW 51040, N'Administration lock unavailable.', 1;
            """, cancellationToken);

    public static async Task<Store?> FindAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var stores = await db.Stores.AsNoTracking().OrderBy(store => store.Id).Take(2).ToListAsync(cancellationToken);
        return stores.Count == 1 ? stores[0] : null;
    }
}
