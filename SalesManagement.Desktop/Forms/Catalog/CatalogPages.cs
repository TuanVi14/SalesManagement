using System.Globalization;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Catalog;

internal sealed class CatalogPages(SessionManager session, bool canWrite, bool canReadCost,
    Func<SessionExpiredException, Task> expireSession)
{
    private const decimal MaxAmount = 9_999_999_999_999.999999m;
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    internal Control? Create(string page) => page switch
    {
        "Products" => Tabs(("Hàng hóa", Products()), ("Nhóm hàng", Items("product-groups", "nhóm hàng")),
            ("Đơn vị tính", Items("units", "đơn vị tính"))),
        "Partners" => Tabs(("Đối tác", Partners()), ("Nhóm đối tác", Items("partner-groups", "nhóm đối tác"))),
        "Inventory" => Tabs(("Kho hàng", Items("warehouses", "kho hàng")), ("Danh mục quỹ", Items("cash-accounts", "quỹ"))),
        _ => null
    };

    private CatalogList<ProductResponse> Products()
    {
        CatalogColumn[] columns =
        [
            new("Mã", "code", 70), new("Tên hàng", "name", 155), new("Nhóm", null),
            new("ĐVT cơ sở", null, 70), new("Barcode", null, 95), new("Giá bán", null),
            new("Tồn tối thiểu", null), new("Trạng thái", null)
        ];
        if (canReadCost) columns = [.. columns, new("Giá nhập gần nhất", null, 110)];
        return new(session, "products", columns, item =>
        {
            object?[] cells =
            [
                item.Code, item.Name, item.GroupName, item.BaseUnitName,
                string.Join(", ", item.Units.Where(unit => unit.IsActive && unit.Barcode is not null).Select(unit => unit.Barcode)),
                Number(item.DefaultSalePrice), Number(item.MinStockBase), Status(item.IsActive)
            ];
            if (canReadCost) cells = [.. cells, item.LastPurchasePrice is { } price ? Number(price) : null];
            return new(item.Id, item.IsActive, item.RowVersion, cells);
        }, EditProductAsync, canWrite, expireSession, "product-groups");
    }

    private CatalogList<PartnerResponse> Partners() => new(session, "partners",
        [
            new("Mã", "code", 70), new("Tên đối tác", "name", 160), new("Tên viết tắt", null),
            new("Điện thoại", null), new("Khu vực", null), new("Nhóm", null),
            new("Vai trò", null, 115), new("Trạng thái", null)
        ],
        item => new(item.Id, item.IsActive, item.RowVersion,
            [item.Code, item.FullName, item.ShortName, item.Phone, item.Region, item.GroupName,
                item.IsCustomer && item.IsSupplier ? "Khách hàng và NCC" : item.IsCustomer ? "Khách hàng" : "Nhà cung cấp",
                Status(item.IsActive)]),
        EditPartnerAsync, canWrite, expireSession, "partner-groups", partnerRoles: true);

    private CatalogList<CatalogItem> Items(string route, string subject)
    {
        CatalogColumn[] columns = [new("Mã", "code", 70), new("Tên", "name", 180), new("Trạng thái", null)];
        if (route == "warehouses") columns = [.. columns, new("Kho mặc định", null)];
        if (route == "cash-accounts") columns = [.. columns, new("Phương thức", null)];
        return new(session, route, columns, item =>
        {
            object?[] cells = [item.Code, item.Name, Status(item.IsActive)];
            if (route == "warehouses") cells = [.. cells, item.IsDefault ? "Có" : ""];
            if (route == "cash-accounts") cells = [.. cells, item.Method == 1 ? "Tiền mặt" : "Chuyển khoản"];
            return new(item.Id, item.IsActive, item.RowVersion, cells);
        }, (item, ct) => EditItemAsync(route, subject, item, ct), canWrite, expireSession);
    }

    private async Task<CatalogEditor> EditItemAsync(string route, string subject, CatalogItem? item, CancellationToken ct)
    {
        var groups = route == "product-groups"
            ? await CatalogList<object>.ReadLookupAsync(session, route, ct)
            : [];
        var dialog = new CatalogEditor(subject, item is not null, ct);
        var code = dialog.TextField("code", "Mã", 50, item?.Code);
        var name = dialog.TextField("name", "Tên", 250, item?.Name);
        var parent = route == "product-groups"
            ? Group(dialog, "parentId", "Nhóm cha", groups.Where(group => group.Id != item?.Id), item?.ParentId)
            : null;
        var defaultWarehouse = route == "warehouses" ? dialog.Check("isDefault", "Kho mặc định", item?.IsDefault == true) : null;
        if (item?.IsDefault == true && defaultWarehouse is not null) defaultWarehouse.Enabled = false;
        var method = route == "cash-accounts"
            ? dialog.Choice<short?>("method", "Phương thức", [new(1, "Tiền mặt"), new(2, "Chuyển khoản")], item?.Method ?? 1)
            : null;
        dialog.BuildRequest = () => new CatalogItemRequest(
            Code: dialog.Required(code), Name: dialog.Required(name), IsActive: item?.IsActive ?? true,
            RowVersion: item?.RowVersion, ParentId: parent is null ? null : CatalogEditor.Selection<long?>(parent),
            IsDefault: defaultWarehouse?.Checked ?? false, Method: method is null ? null : CatalogEditor.Selection<short?>(method));
        return dialog;
    }

    private async Task<CatalogEditor> EditPartnerAsync(PartnerResponse? item, CancellationToken ct)
    {
        var groups = await CatalogList<object>.ReadLookupAsync(session, "partner-groups", ct);
        var dialog = new CatalogEditor("đối tác", item is not null, ct);
        var code = dialog.TextField("code", "Mã đối tác", 50, item?.Code);
        var name = dialog.TextField("fullName", "Tên đối tác", 250, item?.FullName);
        var shortName = dialog.TextField("shortName", "Tên viết tắt", 100, item?.ShortName);
        var phone = dialog.TextField("phone", "Điện thoại", 30, item?.Phone);
        var address = dialog.TextField("address", "Địa chỉ", 500, item?.Address, multiline: true);
        var region = dialog.TextField("region", "Khu vực", 250, item?.Region);
        var group = Group(dialog, "groupId", "Nhóm đối tác", groups, item?.GroupId);
        var customer = dialog.Check("isCustomer", "Khách hàng", item?.IsCustomer ?? true);
        var supplier = dialog.Check("isSupplier", "Nhà cung cấp", item?.IsSupplier ?? false);
        dialog.BuildRequest = () =>
        {
            if (!customer.Checked && !supplier.Checked)
                dialog.SetError(customer, "Chọn ít nhất một vai trò.");
            return new PartnerRequest(
                Code: dialog.Required(code), FullName: dialog.Required(name), ShortName: CatalogEditor.Optional(shortName),
                Phone: CatalogEditor.Optional(phone), Address: CatalogEditor.Optional(address), Region: CatalogEditor.Optional(region),
                GroupId: CatalogEditor.Selection<long?>(group), IsCustomer: customer.Checked, IsSupplier: supplier.Checked,
                IsActive: item?.IsActive ?? true, RowVersion: item?.RowVersion);
        };
        return dialog;
    }

    private async Task<CatalogEditor> EditProductAsync(ProductResponse? item, CancellationToken ct)
    {
        var groups = await CatalogList<object>.ReadLookupAsync(session, "product-groups", ct);
        var units = await CatalogList<object>.ReadLookupAsync(session, "units", ct);
        var baseRecord = item?.Units.FirstOrDefault(unit => unit.UnitId == item.BaseUnitId);
        var dialog = new CatalogEditor("hàng hóa", item is not null, ct);
        var code = dialog.TextField("code", "Mã hàng", 50, item?.Code);
        var name = dialog.TextField("name", "Tên hàng", 250, item?.Name);
        var type = dialog.TextField("type", "Loại hàng", 100, item?.Type);
        var group = Group(dialog, "groupId", "Nhóm hàng", groups, item?.GroupId);
        var baseUnit = dialog.Choice<long>("baseUnitId", "Đơn vị cơ sở",
            UnitChoices(units.Where(unit => unit.IsActive || unit.Id == item?.BaseUnitId)),
            item?.BaseUnitId ?? 0);
        var barcode = dialog.TextField("barcode", "Barcode đơn vị cơ sở", 100, baseRecord?.Barcode);
        var salePrice = dialog.TextField("defaultSalePrice", "Giá bán", 22, Number(item?.DefaultSalePrice ?? 0));
        if (canReadCost && item?.LastPurchasePrice is { } price)
            dialog.TextField("lastPurchasePrice", "Giá nhập gần nhất", 22, Number(price)).ReadOnly = true;
        var minimum = dialog.TextField("minStockBase", "Tồn tối thiểu", 22, Number(item?.MinStockBase ?? 0));
        var conversions = dialog.Add("units", "Đơn vị quy đổi",
            new ProductUnitEditor(units, item?.Units ?? []));
        var selectedUnit = item?.BaseUnitId ?? 0;
        var originalUnit = selectedUnit;
        conversions.SetBase(0, null, selectedUnit);
        baseUnit.SelectionChangeCommitted += (_, _) =>
        {
            var next = CatalogEditor.Selection<long>(baseUnit);
            if (next == selectedUnit) return;
            var existingBarcode = conversions.SetBase(selectedUnit, CatalogEditor.Optional(barcode), next);
            if (item?.Units.Any(unit => unit.UnitId == next) == true) barcode.Text = existingBarcode ?? "";
            else if (item?.Units.Any(unit => unit.UnitId == selectedUnit) == true) barcode.Clear();
            if (originalUnit == 0)
            {
                originalUnit = next;
            }
            else
            {
                conversions.ResetFactors(leavingOriginal: selectedUnit == originalUnit, returningToOriginal: next == originalUnit);
                dialog.ShowNotice(next == originalUnit
                    ? "Đã khôi phục các hệ số đã nhập theo đơn vị cơ sở ban đầu."
                    : "Đã đổi đơn vị cơ sở. Nhập lại hệ số cho các dòng quy đổi theo đơn vị mới.");
            }
            selectedUnit = next;
        };
        dialog.BuildRequest = () =>
        {
            var unitId = CatalogEditor.Selection<long>(baseUnit);
            if (unitId == 0) dialog.SetError(baseUnit, "Chọn đơn vị cơ sở.");
            var productUnits = conversions.Read(unitId, CatalogEditor.Optional(barcode),
                message => dialog.SetError(conversions, message));
            if (productUnits is null) return null;

            return new ProductRequest(
                Code: dialog.Required(code), Name: dialog.Required(name), GroupId: CatalogEditor.Selection<long?>(group),
                Type: CatalogEditor.Optional(type), BaseUnitId: unitId, DefaultSalePrice: Amount(dialog, salePrice),
                LastPurchasePrice: null,
                MinStockBase: Amount(dialog, minimum), IsActive: item?.IsActive ?? true,
                RowVersion: item?.RowVersion, Units: productUnits);
        };
        if (item is not null)
        {
            dialog.ConfirmSave = value =>
            {
                var request = (ProductRequest)value;
                var unitsChanged = item.Units.Any(previous => request.Units.Any(unit =>
                    unit.UnitId == previous.UnitId && unit.IsActive != previous.IsActive));
                if (!unitsChanged && request.BaseUnitId == item.BaseUnitId) return true;
                var message = request.BaseUnitId != item.BaseUnitId
                    ? "Xác nhận đổi đơn vị cơ sở. Kiểm tra lại hệ số và trạng thái của các đơn vị quy đổi."
                    : "Xác nhận thay đổi trạng thái của đơn vị quy đổi.";
                return MessageBox.Show(dialog, message, "Thay đổi đơn vị hàng hóa", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            };
        }
        return dialog;
    }

    internal static bool TryAmount(string? text, out decimal value)
    {
        var trimmed = (text ?? "").Trim();
        var separator = trimmed.IndexOf(',');
        return decimal.TryParse(trimmed, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Vietnamese, out value)
            && value >= 0 && value <= MaxAmount && (separator < 0 || trimmed.Length - separator - 1 <= 6);
    }

    internal static string Number(decimal value) => value.ToString("0.######", Vietnamese);

    internal static IEnumerable<CatalogChoice<long>> UnitChoices(IEnumerable<CatalogItem> units) =>
        units.Select(unit => new CatalogChoice<long>(unit.Id, $"{unit.Name} ({unit.Code}){(unit.IsActive ? "" : " · đã ngừng")}"));

    private static decimal Amount(CatalogEditor dialog, TextBox field)
    {
        if (!TryAmount(field.Text, out var value))
            dialog.SetError(field, "Nhập số không âm, tối đa 13 chữ số nguyên và 6 chữ số thập phân. Dùng dấu phẩy.");
        return value;
    }

    private static ComboBox Group(CatalogEditor dialog, string key, string caption, IEnumerable<CatalogItem> items, long? selected) =>
        dialog.Choice(key, caption, items.Where(group => group.IsActive || group.Id == selected)
            .Select(group => new CatalogChoice<long?>(group.Id, $"{group.Name} ({group.Code})"))
            .Prepend(new(null, "Không chọn nhóm")), selected);

    private static string Status(bool active) => active ? "Đang sử dụng" : "Ngừng sử dụng";

    private static TabControl Tabs(params (string Caption, Control Content)[] pages)
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, Name = "CatalogTabs" };
        foreach (var (caption, content) in pages)
        {
            var tab = new TabPage(caption);
            tab.Controls.Add(content);
            tabs.TabPages.Add(tab);
        }
        return tabs;
    }
}
