using Microsoft.EntityFrameworkCore;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Api.Catalog;

public sealed partial class CatalogService
{
    public async Task<PagedResult<PartnerResponse>> ListPartnersAsync(CatalogQuery filter, CancellationToken ct)
    {
        var store = await RequireStoreAsync(ct);
        var partners = db.Partners.AsNoTracking().Where(x => x.StoreId == store.Id);
        if (Clean(filter.Search) is { } search)
            partners = partners.Where(x => EF.Functions.Collate(x.Code, SearchCollation).Contains(search) ||
                EF.Functions.Collate(x.FullName, SearchCollation).Contains(search) ||
                (x.ShortName != null && EF.Functions.Collate(x.ShortName, SearchCollation).Contains(search)) ||
                (x.Region != null && EF.Functions.Collate(x.Region, SearchCollation).Contains(search)) ||
                (x.Phone != null && x.Phone.Contains(search)));
        if (filter.IsActive is { } active)
            partners = partners.Where(x => x.IsActive == active);
        if (filter.GroupId is { } groupId)
            partners = partners.Where(x => x.GroupId == groupId);
        partners = filter.PartnerRole switch
        {
            "customer" => partners.Where(x => x.IsCustomer),
            "supplier" => partners.Where(x => x.IsSupplier),
            "both" => partners.Where(x => x.IsCustomer && x.IsSupplier),
            _ => partners
        };
        var count = await partners.LongCountAsync(ct);
        var page = ApplyPage(partners, filter, x => x.Id, x => x.Code, x => x.FullName);
        return new PagedResult<PartnerResponse>(await Partners(page).ToListAsync(ct), filter.Page, filter.PageSize, count);
    }

    public async Task<PartnerResponse> GetPartnerAsync(long id, CancellationToken ct) =>
        await ReadPartnerAsync((await RequireStoreAsync(ct)).Id, id, ct);

    public Task<PartnerResponse> SavePartnerAsync(long? id, PartnerRequest request, long userId, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var store = await RequireStoreAsync(ct);
            var partners = db.Partners.Where(x => x.StoreId == store.Id);
            var partner = id is { } key ? await FindAsync(partners, key, ct) : new Partner();
            if (id.HasValue)
                CheckVersion(db.Entry(partner), request.RowVersion);

            var code = Required(request.Code, 50, "code");
            if (!request.IsCustomer && !request.IsSupplier)
                throw Invalid("isCustomer", "partner_role_required");
            if (request.GroupId is { } groupId && !await db.PartnerGroups.AnyAsync(x =>
                x.StoreId == store.Id && x.Id == groupId && (x.IsActive || partner.GroupId == groupId), ct))
                throw Invalid("groupId", "invalid_partner_group");
            await CheckCodeAsync(partners, id, code, ct);

            partner.Code = code;
            partner.FullName = Required(request.FullName, 250, "fullName");
            partner.ShortName = Optional(request.ShortName, 100, "shortName");
            partner.Phone = Optional(request.Phone, 30, "phone");
            partner.Address = Optional(request.Address, 500, "address");
            partner.Region = Optional(request.Region, 250, "region");
            partner.GroupId = request.GroupId;
            partner.IsCustomer = request.IsCustomer;
            partner.IsSupplier = request.IsSupplier;
            partner.IsActive = request.IsActive;
            Stamp(db.Entry(partner), store.Id, userId, !id.HasValue);
            await db.SaveChangesAsync(ct);
            await AuditAsync(store.Id, userId, id.HasValue ? "CatalogUpdated" : "CatalogCreated", "partners", partner.Id, ct);
            return await ReadPartnerAsync(store.Id, partner.Id, ct);
        }, ct);

    public Task<PartnerResponse> SetPartnerStatusAsync(long id, CatalogStatusRequest request, long userId, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var store = await RequireStoreAsync(ct);
            var partner = await FindAsync(db.Partners.Where(x => x.StoreId == store.Id), id, ct);
            CheckVersion(db.Entry(partner), request.RowVersion);
            partner.IsActive = request.IsActive;
            Stamp(db.Entry(partner), store.Id, userId, false);
            await db.SaveChangesAsync(ct);
            await AuditAsync(store.Id, userId, StatusAction(request), "partners", id, ct);
            return await ReadPartnerAsync(store.Id, id, ct);
        }, ct);

    private async Task<PartnerResponse> ReadPartnerAsync(long storeId, long id, CancellationToken ct) =>
        await Partners(db.Partners.AsNoTracking().Where(x => x.StoreId == storeId && x.Id == id))
            .SingleOrDefaultAsync(ct) ?? throw new CatalogFailure(404, "catalog_not_found");

    private IQueryable<PartnerResponse> Partners(IQueryable<Partner> query) =>
        query.Select(x => new PartnerResponse(x.Id, x.Code, x.FullName, x.ShortName, x.Phone, x.Address, x.Region, x.GroupId,
            x.IsCustomer, x.IsSupplier, x.IsActive, x.RowVersion,
            db.PartnerGroups.Where(g => g.StoreId == x.StoreId && g.Id == x.GroupId).Select(g => g.Name).FirstOrDefault()));
}
