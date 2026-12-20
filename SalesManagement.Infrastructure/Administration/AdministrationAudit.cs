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
    public static async Task<Store?> FindAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var stores = await db.Stores.AsNoTracking().OrderBy(store => store.Id).Take(2).ToListAsync(cancellationToken);
        return stores.Count == 1 ? stores[0] : null;
    }
}
