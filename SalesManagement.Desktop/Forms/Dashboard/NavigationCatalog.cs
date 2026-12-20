using SalesManagement.Contracts.Authentication;

namespace SalesManagement.Desktop.Forms.Dashboard;

public sealed record NavigationModule(string Key, string Caption, params string[] Permissions);

public static class NavigationCatalog
{
    public static IReadOnlyList<NavigationModule> Modules { get; } = Array.AsReadOnly<NavigationModule>(
    [
        new("Overview", "Tổng quan"),
        new("Sales", "Bán hàng", "SalePost"),
        new("Purchasing", "Mua hàng", "PurchasePost"),
        new("Returns", "Trả hàng", "SaleReturnPost", "PurchaseReturnPost"),
        new("Products", "Hàng hóa", "CatalogRead", "CatalogWrite"),
        new("Partners", "Đối tác", "CatalogRead", "CatalogWrite"),
        new("Inventory", "Kho hàng", "InventoryRead", "InventoryCountDraft", "InventoryAdjustPost", "OpeningPost"),
        new("Debt", "Công nợ", "DebtReadAll"),
        new("Cash", "Thu chi", "CashReceiptPost", "CashExpensePost", "CashReport"),
        new("Reports", "Báo cáo", "ProfitReport", "CashReport"),
        new("System", "Hệ thống", "UserAdmin", "SettingsWrite", "BackupManage", "AuditRead")
    ]);

    public static IReadOnlyList<NavigationModule> GetVisible(SessionProfileResponse profile)
    {
        var granted = profile.PermissionCodes.ToHashSet(StringComparer.Ordinal);
        return Modules.Where(module => module.Permissions.Length == 0 || module.Permissions.Any(granted.Contains))
            .ToArray();
    }
}
