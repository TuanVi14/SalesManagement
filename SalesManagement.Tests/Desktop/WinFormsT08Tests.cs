using System.Net;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests
{
    [Fact]
    public Task PurchaseUnitsUseTypedDropdownValuesAndHistoricalSnapshots() => RunStaAsync(() =>
    {
        using var form = new Form { Size = new Size(1080, 670) };
        using var lines = new PurchaseLines();
        form.Controls.Add(lines);
        lines.LoadChoices([new(4, "Kho")], [new(6, "Chai"), new(7, "Thùng"), new(8, "Hộp")]);
        var product = new ProductResponse(3, "QA", "Tên tiếng Việt dài cần xem đầy đủ", null, null, 6, 0, null, 0,
            true, new byte[8], [new(6, 1, "123"), new(7, 10, "456"), new(8, 2, null, false)]);
        var stage = 0;
        RunWithObservation(form, () =>
        {
            if (stage++ != 0) return true;
            lines.AddProduct(product, 4, "123");
            Assert.True(lines.EndEdit());
            var row = lines.Rows[0];
            Assert.Equal(product.Name, row.Cells["name"].ToolTipText);
            lines.CurrentCell = row.Cells["unit"];
            Assert.True(lines.BeginEdit(true));
            var combo = Assert.IsType<DataGridViewComboBoxEditingControl>(lines.EditingControl);
            Assert.Equal(typeof(long), row.Cells["unit"].ValueType);
            combo.SelectedValue = 7L;
            Assert.True(lines.EndEdit());
            row.Cells["quantity"].Value = "2";
            row.Cells["price"].Value = "250000";
            Assert.Equal("20", row.Cells["baseQuantity"].Value);
            Assert.True(lines.TryRead(out var request, out var error), error);
            Assert.Equal(new PurchaseLineRequest(3, 4, 7, 2, 250000), Assert.Single(request));
            Assert.Equal(500000m, lines.PreviewSubtotal());
            lines.CurrentCell = row.Cells["unit"];
            Assert.True(lines.BeginEdit(true));
            combo = Assert.IsType<DataGridViewComboBoxEditingControl>(lines.EditingControl);
            combo.SelectedValue = 6L;
            Assert.True(lines.EndEdit());
            Assert.Equal("2", row.Cells["baseQuantity"].Value);
            lines.AddProduct(product, 4, "456");
            Assert.True(lines.EndEdit());
            Assert.True(lines.TryRead(out request, out error), error);
            Assert.Equal(new long[] { 6, 7 }, request.Select(x => x.UnitId));
            lines.CurrentCell = row.Cells["quantity"];
            lines.ReplaceCurrent(product with { Id = 9, Code = "QA2" }, "456");
            Assert.True(lines.EndEdit());
            Assert.True(lines.TryRead(out request, out error), error);
            Assert.Equal(new PurchaseLineRequest(9, 4, 7, 1, 0), request[0]);
            var saved = new PurchaseLineResponse(1, 1, 3, "QA", product.Name, 4, 7, "Thùng snapshot", 2, 10, 20,
                250000, false, 500000, 50000, 450000);
            var inactive = product with { Units = [new(6, 1, "123"), new(7, 10, "456", false)] };
            lines.Apply([saved], new Dictionary<long, ProductResponse> { [3] = inactive }, posted: false);
            Assert.False(lines.TryRead(out _, out error));
            Assert.Contains("không còn sử dụng", error);
            lines.Apply([saved], new Dictionary<long, ProductResponse> { [3] = product }, posted: true);
            lines.ReadOnly = true;
            Assert.Equal("Thùng snapshot", lines.Rows[0].Cells["unit"].FormattedValue);
            Assert.Equal("20", lines.Rows[0].Cells["baseQuantity"].Value);
            Assert.False(lines.BeginEdit(true));
            return true;
        });
    });

    [Fact]
    public Task PurchaseDiscountPreviewAndSavedAmountAreConsistent() => RunStaAsync(() =>
    {
        var draft = new PurchaseDocumentResponse(41, null, 0, DateOnly.FromDateTime(DateTime.Today), 2, "NCC QA",
            null, null, 500000, 0, 500000, 200000, 300000, 5, null, new byte[8], DateTime.UtcNow, null,
            [new(1, 1, 3, "QA", "Nước uống QA", 4, 6, "Chai", 10, 1, 10, 50000, false, 500000, 0, 500000)]);
        var saved = draft with { DiscountAmount = 50000, Total = 450000, OutstandingAmount = 250000,
            Lines = [draft.Lines[0] with { AllocatedDiscount = 50000, NetAmount = 450000 }] };
        var saves = 0;
        using var transport = new AuthenticationClient(new TestHandler(async (request, ct) =>
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/v1/partners": return Json(new PagedResult<PartnerResponse>([new(2, "NCC", "NCC QA", null, null, null, null, null, false, true, true, new byte[8])], 1, 200, 1));
                case "/api/v1/warehouses": return Json(new PagedResult<CatalogItem>([new(4, "KHO", "Kho QA", true, new byte[8])], 1, 200, 1));
                case "/api/v1/units": return Json(new PagedResult<CatalogItem>([new(6, "CHAI", "Chai", true, new byte[8])], 1, 200, 1));
                case "/api/v1/cash-accounts": return Json(new PagedResult<CatalogItem>([new(5, "QUY", "Quỹ QA", true, new byte[8], Method: 1)], 1, 200, 1));
                case "/api/v1/products/3": return Json(new ProductResponse(3, "QA", "Nước uống QA", null, null, 6, 0, null, 0, true, new byte[8], [new(6, 1, "123")]));
                case "/api/v1/documents/41":
                    if (request.Method == HttpMethod.Patch)
                    {
                        var body = await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<PurchaseDraftRequest>(request.Content!, cancellationToken: ct);
                        Assert.NotNull(body);
                        Assert.Equal(10m, body.DiscountPercent);
                        Assert.Null(body.DiscountAmount);
                        Assert.Equal(200000m, body.PaidAmount);
                        Assert.Equal(10m, Assert.Single(body.Lines).Quantity);
                        saves++;
                        if (saves == 1) return new HttpResponseMessage(HttpStatusCode.Forbidden);
                        if (saves == 2) return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
                        {
                            Content = new StringContent("{\"code\":\"invalid_purchase_discount\"}", System.Text.Encoding.UTF8, "application/problem+json")
                        };
                        if (saves == 3) return new HttpResponseMessage(HttpStatusCode.Conflict)
                        {
                            Content = new StringContent("{\"code\":\"stale_row_version\"}", System.Text.Encoding.UTF8, "application/problem+json")
                        };
                    }
                    return Json(saves == 3 ? draft : saved);
                default: throw new InvalidOperationException("Unexpected request");
            }
        }));
        using var editor = new PurchaseEditor(new SessionManager(transport, Endpoint, FreshTokens()), new(), draft, CancellationToken.None);
        editor.UpdateConnection(true);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var mode = Find<ComboBox>(editor, "PurchaseDiscountType");
            var discount = Find<TextBox>(editor, "PurchaseDiscount");
            var summary = Find<Label>(editor, "PurchaseTotals");
            var paid = Find<TextBox>(editor, "PurchasePaid");
            var lines = Find<DataGridView>(editor, "PurchaseLines");
            if (stage == 0 && Find<Button>(editor, "PurchasePost").Enabled)
            {
                mode.SelectedIndex = 2;
                discount.Text = "10";
                Assert.Contains("CK 50.000 đ (10%)", summary.Text);
                Assert.Contains("Tổng 450.000 đ", summary.Text);
                Assert.Contains("Phải trả 250.000 đ", summary.Text);
                mode.SelectedIndex = 1;
                discount.Text = "50000";
                Assert.Contains("Tổng 450.000 đ", summary.Text);
                lines.Rows[0].Cells["quantity"].Value = "20";
                Assert.Contains("Tổng 950.000 đ", summary.Text);
                lines.Rows[0].Cells["quantity"].Value = "10";
                mode.SelectedIndex = 2;
                paid.Text = "0";
                discount.Text = "100";
                Assert.Contains("Tổng 0 đ", summary.Text);
                discount.Text = "101";
                Assert.Contains("Kiểm tra", summary.Text);
                discount.Text = "0";
                Assert.Contains("Tổng 500.000 đ", summary.Text);
                discount.Text = "10";
                paid.Text = "200000";
                stage++;
                Find<Button>(editor, "PurchaseSave").PerformClick();
            }
            else if (stage == 1 && saves == 1 && Find<Button>(editor, "PurchaseSave").Enabled)
            {
                Assert.Contains("không được cấp quyền", Find<Label>(editor, "PurchaseEditorNotice").Text);
                stage++;
                Find<Button>(editor, "PurchaseSave").PerformClick();
            }
            else if (stage == 2 && saves == 2 && Find<Button>(editor, "PurchaseSave").Enabled)
            {
                Assert.Contains("Chiết khấu không hợp lệ", Find<Label>(editor, "PurchaseEditorNotice").Text);
                stage++;
                Find<Button>(editor, "PurchaseSave").PerformClick();
            }
            else if (stage == 3 && saves == 3 && Find<Button>(editor, "PurchaseReload").Enabled)
            {
                Assert.False(Find<Button>(editor, "PurchaseSave").Enabled);
                Assert.Contains("Hóa đơn đã thay đổi", Find<Label>(editor, "PurchaseEditorNotice").Text);
                stage++;
                Find<Button>(editor, "PurchaseReload").PerformClick();
            }
            else if (stage == 4 && Find<Button>(editor, "PurchasePost").Enabled)
            {
                mode.SelectedIndex = 2;
                discount.Text = "10";
                stage++;
                Find<Button>(editor, "PurchaseSave").PerformClick();
            }
            else if (stage == 5 && saves == 4 && summary.Text.StartsWith("Server", StringComparison.Ordinal))
            {
                Assert.Equal(1, mode.SelectedIndex);
                Assert.Equal("50000", discount.Text);
                Assert.Contains("Tổng 450.000 đ", summary.Text);
                stage++;
                Find<Button>(editor, "PurchaseReload").PerformClick();
            }
            else if (stage == 6 && Find<Button>(editor, "PurchasePost").Enabled)
            {
                Assert.Contains("Tổng 450.000 đ", summary.Text);
                Assert.Equal("50000", discount.Text);
                return true;
            }
            return false;
        });
    });

    [Fact]
    public Task PurchaseEditorRecoversAfterLostPostResponse() => RunStaAsync(() =>
    {
        var profile = Profile with { RoleCodes = ["Warehouse"], PermissionCodes = ["PurchasePost", "CatalogRead"] };
        var draft = new PurchaseDocumentResponse(41, null, 0, new DateOnly(2026, 12, 20), 2, "Nhà cung cấp thử nghiệm – tên tiếng Việt dài",
            null, null, 500_000, 0, 500_000, 200_000, 300_000, 5, null, new byte[8], DateTime.UtcNow, null,
            [new(1, 1, 3, "SP-QA", "Nước uống đóng chai – hàng thử nghiệm", 4, 6, "Chai", 10, 1, 10, 50_000, false, 500_000, 0, 500_000)]);
        var serialized = System.Text.Json.JsonSerializer.Serialize(draft, System.Text.Json.JsonSerializerOptions.Web);
        Assert.NotNull(System.Text.Json.JsonSerializer.Deserialize<PurchaseDocumentResponse>(serialized, System.Text.Json.JsonSerializerOptions.Web));
        var keys = new List<string>();
        var detailReads = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/auth/me") return Task.FromResult(Json(profile));
            if (path.StartsWith("/health/", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            if (path == "/api/v1/documents") return Task.FromResult(Json(new PagedResult<PurchaseDocumentResponse>([draft], 1, 50, 1)));
            if (path == "/api/v1/documents/41")
            {
                detailReads++;
                return Task.FromResult(Json(draft));
            }
            if (path == "/api/v1/documents/41/post")
            {
                keys.Add(request.Headers.GetValues("Idempotency-Key").Single());
                if (keys.Count == 1) return Task.FromException<HttpResponseMessage>(new HttpRequestException("Lost response"));
                return Task.FromResult(Json(draft with { Status = 1, Number = "MH-2026-000001" }));
            }
            if (path == "/api/v1/partners")
                return Task.FromResult(Json(new PagedResult<PartnerResponse>([new(2, "NCC", "NCC thử", null, null, null, null, null, false, true, true, new byte[8])], 1, 200, 1)));
            if (path == "/api/v1/warehouses")
                return Task.FromResult(Json(new PagedResult<CatalogItem>([new(4, "KHO-QA", "Kho thử", true, new byte[8], IsDefault: true)], 1, 200, 1)));
            if (path == "/api/v1/units")
                return Task.FromResult(Json(new PagedResult<CatalogItem>([new(6, "CHAI", "Chai", true, new byte[8])], 1, 200, 1)));
            if (path == "/api/v1/cash-accounts")
                return Task.FromResult(Json(new PagedResult<CatalogItem>([new(5, "TM", "Quỹ tiền mặt thử", true, new byte[8], Method: 1)], 1, 200, 1)));
            if (path == "/api/v1/products/3")
                return Task.FromResult(Json(new ProductResponse(3, "SP-QA", "Nước uống đóng chai – hàng thử nghiệm", null, null, 6, 60_000, null, 0, true, new byte[8], [new(6, 1, "123456789")])));

            throw new InvalidOperationException("Unexpected request " + path);
        }));
        var session = new SessionManager(transport, Endpoint, FreshTokens());
        var send = typeof(SessionManager).GetMethod("SendCatalogAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var probe = (Task)send.MakeGenericMethod(typeof(PurchaseDocumentResponse)).Invoke(session, [HttpMethod.Get, "documents/41", null, CancellationToken.None, null, null])!;
        probe.GetAwaiter().GetResult();
        using var main = new MainForm(transport, session, profile,
            pollIntervalMilliseconds: 150);
        using var confirm = new System.Windows.Forms.Timer { Interval = 50 };
        confirm.Tick += (_, _) =>
        {
            var window = FindWindow("#32770", "Xác nhận ghi sổ mua hàng");
            if (window != 0) SendMessage(window, 0x0111, 6, 0);
        };
        confirm.Start();
        var stage = 0;
        var diagnostic = "";
        try
        {
        RunWithObservation(main, () =>
        {
            var editor = Application.OpenForms.Cast<Form>().SingleOrDefault(form => form.Name == "PurchaseEditor" && form.Visible);
            if (stage == 2 && editor is not null)
                diagnostic = $"post={Find<Button>(editor, "PurchasePost").Enabled}, notice={Find<Label>(editor, "PurchaseEditorNotice").Text}";
            else if (stage == 2)
                diagnostic = Find<Label>(main, "PurchaseNotice").Text;
            switch (stage)
            {
                case 0 when ConnectionText(main) == "Đã kết nối":
                    Find<Button>(main, "PurchasingNavigation").PerformClick();
                    stage++;
                    break;
                case 1 when main.Controls.Find("PurchaseList", true).SingleOrDefault() is DataGridView { Rows.Count: 1 }:
                    Capture(main, "t08-purchase-list-populated");
                    stage++;
                    Find<Button>(main, "PurchaseOpen").PerformClick();
                    break;
                case 2 when editor is not null && Find<Button>(editor, "PurchasePost").Enabled:
                    Capture(editor, "t08-purchase-editor");
                    stage++;
                    Find<Button>(editor, "PurchasePost").PerformClick();
                    break;
                case 3 when editor is not null && keys.Count == 1 &&
                    Find<Label>(editor, "PurchaseEditorNotice").Text.Contains("Chưa xác định", StringComparison.Ordinal):
                    Assert.False(Find<Button>(editor, "PurchasePost").Enabled);
                    stage++;
                    Find<Button>(editor, "PurchaseReload").PerformClick();
                    break;
                case 4 when editor is not null && detailReads >= 2 && Find<Button>(editor, "PurchasePost").Enabled:
                    stage++;
                    Find<Button>(editor, "PurchasePost").PerformClick();
                    break;
                case 5 when editor is not null && keys.Count == 2 && Find<Label>(editor, "PurchaseHeading").Text.Contains("MH-2026-000001"):
                    Assert.Equal(keys[0], keys[1]);
                    Assert.True(Find<DataGridView>(editor, "PurchaseLines").ReadOnly);
                    Assert.False(Find<Button>(editor, "PurchaseSave").Enabled);
                    Assert.False(Find<Button>(editor, "PurchasePost").Enabled);
                    Capture(editor, "t08-purchase-posted");
                    return true;
            }
            return false;
        });
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Purchase stage {stage}, requests {keys.Count}, reads {detailReads}, {diagnostic}", error);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PurchaseNavigationRequiresPermission(bool allowed) => RunStaAsync(() =>
    {
        var profile = Profile with
        {
            RoleCodes = allowed ? ["Warehouse"] : ["Cashier"],
            PermissionCodes = allowed ? ["PurchasePost"] : ["CatalogRead"]
        };
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/auth/me") return Task.FromResult(Json(profile));
            if (path.StartsWith("/health/", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            if (path == "/api/v1/documents")
                return Task.FromResult(Json(new PagedResult<PurchaseDocumentResponse>([], 1, 50, 0)));
            throw new InvalidOperationException("Unexpected request " + path);
        }));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile,
            pollIntervalMilliseconds: 150);
        main.WindowState = FormWindowState.Normal;
        main.Size = new Size(1366, 720);
        var stage = 0;
        RunWithObservation(main, () =>
        {
            if (stage == 0 && ConnectionText(main) == "Đã kết nối")
            {
                var navigation = main.Controls.Find("PurchasingNavigation", true);
                Assert.Equal(allowed, navigation.Length == 1);
                if (!allowed) return true;
                ((Button)navigation[0]).PerformClick();
                stage++;
            }
            if (stage == 1 && main.Controls.Find("PurchaseList", true).SingleOrDefault() is DataGridView grid)
            {
                Assert.True(grid.Visible);
                Assert.True(Find<Button>(main, "PurchaseAdd").Visible);
                Capture(main, "t08-purchase-list");
                return true;
            }
            return false;
        });
    });
}
