using System.Net;
using System.Reflection;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task CatalogUsesPermissionsAndRecoversItsListAfterDisconnect(bool canWrite) => RunStaAsync(() =>
    {
        var online = true;
        var searches = new List<string>();
        var version = new byte[8];
        var product = new ProductResponse(1, "NUOC-OI", "Nước ép ổi", 1, "Đồ uống", 1, 25000m,
            canWrite ? 15000m : null, 12m, true, version, [new(1, 1m, "QA-1001"), new(2, 12m, "QA-1012")],
            "Đồ uống", "Chai");
        var profile = Profile with
        {
            RoleCodes = canWrite ? ["Admin"] : ["Warehouse"],
            PermissionCodes = canWrite ? ["CatalogRead", "CatalogWrite", "CostRead", "InventoryRead"]
                : ["CatalogRead", "InventoryRead"]
        };
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var uri = request.RequestUri!;
            if (!online)
                return Task.FromException<HttpResponseMessage>(new HttpRequestException("Offline fixture"));
            var response = uri.AbsolutePath switch
            {
                "/api/v1/auth/me" => Json(profile),
                "/health/live" or "/health/ready" => new HttpResponseMessage(HttpStatusCode.OK),
                "/api/v1/product-groups" => Page(new CatalogItem(1, "NUOC", "Đồ uống", true, version)),
                "/api/v1/units" => Json(new PagedResult<CatalogItem>(
                    [new(1, "CHAI", "Chai", true, version), new(2, "THUNG", "Thùng", true, version)], 1, 200, 2)),
                "/api/v1/partner-groups" => Page(new CatalogItem(1, "DL", "Đại lý", true, version)),
                "/api/v1/partners" => Page(new PartnerResponse(1, "DT-01", "Đại lý Minh An", "Minh An",
                    "0900000000", "Địa chỉ thử", "Miền Tây", 1, true, true, true, version, "Đại lý")),
                "/api/v1/warehouses" => Page(new CatalogItem(1, "KHO-01", "Kho trung tâm", true, version, IsDefault: true)),
                "/api/v1/cash-accounts" => Page(new CatalogItem(1, "TM", "Tiền mặt tại quầy", true, version, Method: 1)),
                "/api/v1/products" => RecordProductSearch(uri.Query),
                "/api/v1/products/1" when request.Method == HttpMethod.Get => Json(product),
                var path => throw new InvalidOperationException("Unexpected catalog fixture request " + path)
            };
            return Task.FromResult(response);
        }));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile,
            pollIntervalMilliseconds: 150);
        main.WindowState = FormWindowState.Normal;
        main.Size = new Size(1366, 720);
        var stage = 0;
        RunWithObservation(main, () =>
        {
            switch (stage)
            {
                case 0 when ConnectionText(main) == "Đã kết nối":
                    online = false;
                    Find<Button>(main, "ProductsNavigation").PerformClick();
                    stage++;
                    break;
                case 1 when FindCatalogControl<Label>(main, "products", "CatalogNotice")?.Text
                    .Contains("Không thể kết nối", StringComparison.Ordinal) == true:
                    Assert.Empty(FindGrid(main, "products")!.Rows);
                    online = true;
                    stage++;
                    break;
                case 2 when FindGrid(main, "products") is { Rows.Count: 1 } grid:
                    Assert.Equal(product.Code, grid.Rows[0].Cells[0].Value);
                    Assert.Equal(canWrite, grid.Columns.Cast<DataGridViewColumn>().Any(column => column.HeaderText == "Giá nhập gần nhất"));
                    var catalog = Find<Control>(main, "Catalog_products");
                    var add = Assert.Single(EnumerateControls(catalog.Controls).OfType<Button>(), button => button.Text == "&Thêm");
                    Assert.Equal(canWrite, add.Visible);
                    var detail = Assert.Single(EnumerateControls(catalog.Controls).OfType<Button>(), button => button.Text == "&Xem chi tiết");
                    Assert.Equal(!canWrite, detail.Visible);
                    var input = Assert.IsType<TextBox>(FindCatalogControl<TextBox>(main, "products", "CatalogSearch"));
                    Assert.True(input.CanSelect);
                    foreach (var control in new Control[] { input, grid, canWrite ? add : detail })
                    {
                        var bounds = main.RectangleToClient(control.Parent!.RectangleToScreen(control.Bounds));
                        Assert.True(main.ClientRectangle.Contains(bounds), $"Catalog control {control.Text} exceeds the client area.");
                    }
                    input.Text = "Nước ép ổi";
                    var search = Assert.Single(EnumerateControls(catalog.Controls).OfType<Button>(), button => button.Text == "&Tìm");
                    search.PerformClick();
                    stage++;
                    break;
                case 3 when searches.Any(query => Uri.UnescapeDataString(query).Contains("search=Nước ép ổi", StringComparison.Ordinal)):
                    var barcodeInput = Assert.IsType<TextBox>(FindCatalogControl<TextBox>(main, "products", "CatalogSearch"));
                    barcodeInput.Text = "QA-1012";
                    var enter = new KeyEventArgs(Keys.Enter);
                    typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(barcodeInput, [enter]);
                    Assert.True(enter.SuppressKeyPress);
                    stage++;
                    break;
                case 4 when searches.Any(query => query.Contains("search=QA-1012", StringComparison.Ordinal)):
                    if (!canWrite)
                        return true;
                    Capture(main, "t06-hang-hoa");
                    var productGrid = Assert.IsType<DataGridView>(FindGrid(main, "products"));
                    productGrid.CurrentCell = productGrid.Rows[0].Cells[0];
                    var productList = Find<Control>(main, "Catalog_products");
                    stage++;
                    Assert.Single(EnumerateControls(productList.Controls).OfType<Button>(), button => button.Text == "&Sửa").PerformClick();
                    break;
                case 5 when Application.OpenForms.Cast<Form>().SingleOrDefault(form => form.Visible && form.Owner == main) is { } editor:
                    ExerciseBaseChange(editor);
                    Capture(editor, "t06-hang-hoa-chi-tiet");
                    ButtonByText(editor, "&Đóng").PerformClick();
                    stage++;
                    break;
                case 6:
                    Find<Button>(main, "PartnersNavigation").PerformClick();
                    stage++;
                    break;
                case 7 when FindGrid(main, "partners")?.Rows.Count == 1:
                    Assert.Contains(FindGrid(main, "partners")!.Rows[0].Cells.Cast<DataGridViewCell>(),
                        cell => Equals(cell.Value, "Khách hàng và NCC"));
                    Capture(main, "t06-doi-tac");
                    Find<Button>(main, "InventoryNavigation").PerformClick();
                    stage++;
                    break;
                case 8 when FindGrid(main, "warehouses")?.Rows.Count == 1:
                    Assert.Contains(FindGrid(main, "warehouses")!.Rows[0].Cells.Cast<DataGridViewCell>(),
                        cell => Equals(cell.Value, "Có"));
                    Capture(main, "t06-kho");
                    Assert.Single(EnumerateControls(main.Controls).OfType<TabControl>()).SelectedIndex = 1;
                    stage++;
                    break;
                case 9 when FindGrid(main, "cash-accounts")?.Rows.Count == 1:
                    Capture(main, "t06-quy");
                    return true;
            }

            return false;
        });

        HttpResponseMessage RecordProductSearch(string query)
        {
            searches.Add(query);
            return Page(product);
        }
    });

    private static void ExerciseBaseChange(Form editor)
    {
        var baseUnit = Find<ComboBox>(editor, "CatalogField_baseUnitId");
        var original = baseUnit.SelectedIndex;
        var conversions = Find<Control>(editor, "CatalogField_units");
        var grid = Assert.Single(EnumerateControls(conversions.Controls).OfType<DataGridView>());
        var oldBase = Assert.Single(grid.Rows.Cast<DataGridViewRow>(), row => Equals(row.Cells[0].Value, 1L));
        var alternate = Assert.Single(grid.Rows.Cast<DataGridViewRow>(), row => Equals(row.Cells[0].Value, 2L));
        Assert.False(oldBase.Visible);
        Assert.Equal("12", alternate.Cells[1].Value);

        ChooseBase(original == 0 ? 1 : 0);
        Assert.True(oldBase.Visible);
        Assert.False(alternate.Visible);
        Assert.Null(oldBase.Cells[1].Value);
        ButtonByText(editor, "&Lưu").PerformClick();
        Assert.Contains("Hệ số phải lớn hơn 0", oldBase.ErrorText, StringComparison.Ordinal);

        ChooseBase(original);
        Assert.False(oldBase.Visible);
        Assert.True(alternate.Visible);
        Assert.Equal("12", alternate.Cells[1].Value);

        void ChooseBase(int index)
        {
            baseUnit.SelectedIndex = index;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(baseUnit, [EventArgs.Empty]);
        }
    }

    [Fact]
    public Task CatalogEditorValidatesBeforePostingAndReloadsAfterConflict() => RunStaAsync(() =>
    {
        var version = new byte[8];
        var profile = Profile with
        {
            RoleCodes = ["Admin"],
            PermissionCodes = ["CatalogRead", "CatalogWrite", "CostRead"]
        };
        var writes = 0;
        var listReads = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var response = request.RequestUri!.AbsolutePath switch
            {
                "/api/v1/auth/me" => Json(profile),
                "/health/live" or "/health/ready" => new HttpResponseMessage(HttpStatusCode.OK),
                "/api/v1/partner-groups" => Page(new CatalogItem(1, "DL", "Đại lý", true, version)),
                "/api/v1/partners" when request.Method == HttpMethod.Post => Conflict(),
                "/api/v1/partners" => ReadPartners(),
                var path => throw new InvalidOperationException("Unexpected catalog fixture request " + path)
            };
            return Task.FromResult(response);
        }));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile);
        var stage = 0;
        RunWithObservation(main, () =>
        {
            var editor = Application.OpenForms.Cast<Form>().SingleOrDefault(form => form.Visible && form.Owner == main);
            switch (stage)
            {
                case 0 when ConnectionText(main) == "Đã kết nối":
                    Find<Button>(main, "PartnersNavigation").PerformClick();
                    stage++;
                    break;
                case 1 when listReads == 1:
                    var catalog = Find<Control>(main, "Catalog_partners");
                    stage++;
                    Assert.Single(EnumerateControls(catalog.Controls).OfType<Button>(), button => button.Text == "&Thêm").PerformClick();
                    break;
                case 2 when editor is not null:
                    ButtonByText(editor, "&Lưu").PerformClick();
                    Assert.Equal(0, writes);
                    Assert.Contains(EnumerateControls(editor.Controls).OfType<Label>(),
                        label => label.Text == "Kiểm tra các trường được đánh dấu.");
                    Find<TextBox>(editor, "CatalogField_code").Text = "DT-01";
                    Find<TextBox>(editor, "CatalogField_fullName").Text = "Đại lý Minh An";
                    Find<CheckBox>(editor, "CatalogField_isSupplier").Checked = true;
                    Capture(editor, "t06-doi-tac-chi-tiet");
                    ButtonByText(editor, "&Lưu").PerformClick();
                    stage++;
                    break;
                case 3 when editor is not null && writes == 1:
                    var reload = ButtonByText(editor, "Tải lại &danh mục");
                    Assert.True(reload.Visible);
                    reload.PerformClick();
                    stage++;
                    break;
                case 4 when editor is null && listReads == 2:
                    Assert.Equal(1, writes);
                    return true;
            }

            return false;
        });

        HttpResponseMessage ReadPartners()
        {
            listReads++;
            return Page(new PartnerResponse(1, "DT-01", "Đại lý Minh An", null,
                null, null, null, 1, true, true, true, version, "Đại lý"));
        }

        HttpResponseMessage Conflict()
        {
            writes++;
            var response = Json(new
            {
                status = 409, code = "duplicate_code",
                fieldErrors = new Dictionary<string, string[]> { ["code"] = ["duplicate_code"] }
            });
            response.StatusCode = HttpStatusCode.Conflict;
            return response;
        }
    });

    private static Button ButtonByText(Form form, string text) =>
        Assert.Single(EnumerateControls(form.Controls).OfType<Button>(), button => button.Text == text);

    private static HttpResponseMessage Page<T>(T item) => Json(new PagedResult<T>([item], 1, 50, 1));

    private static DataGridView? FindGrid(Form main, string route) => FindCatalogControl<DataGridView>(main, route, "CatalogGrid");

    private static T? FindCatalogControl<T>(Form main, string route, string name) where T : Control =>
        main.Controls.Find("Catalog_" + route, true).SingleOrDefault()?.Controls.Find(name, true).OfType<T>().SingleOrDefault();
}
