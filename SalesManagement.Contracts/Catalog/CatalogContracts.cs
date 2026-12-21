using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SalesManagement.Contracts.Catalog;

public sealed record CatalogItem(long Id, string Code, string Name, bool IsActive, byte[] RowVersion,
    long? ParentId = null, bool IsDefault = false, short? Method = null)
{
    public CatalogItem() : this(0, string.Empty, string.Empty, false, []) { }
}

public sealed record CatalogItemRequest(string Code, string Name, bool IsActive = true, byte[]? RowVersion = null,
    long? ParentId = null, bool IsDefault = false, short? Method = null);

public sealed record CatalogStatusRequest([property: JsonRequired] bool IsActive, byte[] RowVersion);

public sealed record ProductUnitRequest(long UnitId, decimal FactorToBase, string? Barcode, bool IsActive = true);

public sealed record ProductResponse(long Id, string Code, string Name, long? GroupId, string? Type, long BaseUnitId,
    decimal DefaultSalePrice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LastPurchasePrice,
    decimal MinStockBase, bool IsActive, byte[] RowVersion, IReadOnlyList<ProductUnitRequest> Units,
    string? GroupName = null, string? BaseUnitName = null);

public sealed record ProductRequest(string Code, string Name, long? GroupId, string? Type, long BaseUnitId,
    decimal DefaultSalePrice, decimal? LastPurchasePrice, decimal MinStockBase, bool IsActive,
    byte[]? RowVersion, IReadOnlyList<ProductUnitRequest> Units);

public sealed record PartnerResponse(long Id, string Code, string FullName, string? ShortName, string? Phone,
    string? Address, string? Region, long? GroupId, bool IsCustomer, bool IsSupplier, bool IsActive, byte[] RowVersion,
    string? GroupName = null);

public sealed record PartnerRequest(string Code, string FullName, string? ShortName, string? Phone, string? Address,
    string? Region, long? GroupId, bool IsCustomer, bool IsSupplier, bool IsActive, byte[]? RowVersion = null);

public sealed class CatalogQuery
{
    [Range(1, 1000000)]
    public int Page { get; set; } = 1;
    [Range(1, 200)]
    public int PageSize { get; set; } = 50;
    [StringLength(250)]
    public string? Search { get; set; }
    public bool? IsActive { get; set; }
    public long? GroupId { get; set; }
    [RegularExpression("code|name|id")]
    public string? Sort { get; set; }
    public bool Descending { get; set; }
    [RegularExpression("customer|supplier|both")]
    public string? PartnerRole { get; set; }
    [StringLength(100)]
    public string? Type { get; set; }
}
