using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using SalesManagement.Contracts.Imports;
using SalesManagement.Contracts.Opening;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [Fact]
    public Task ImportUnknownCommitKeepsKeyAfterStatusLookup() => RunStaAsync(() =>
    {
        var profile = Profile with { RoleCodes = ["Admin"], PermissionCodes = ["CatalogRead", "CatalogWrite"] };
        var row = new ImportRowResult(2, new Dictionary<string, string> { ["code"] = "001" },
            new Dictionary<string, string> { ["code"] = "001" }, []);
        var preview = new ImportResult(427, "units", "preview", new byte[8], 1, 1, 0, 0, 1, 0, [row]);
        var keys = new List<string>();
        var lookups = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var uri = request.RequestUri!.AbsolutePath;
            if (uri == "/api/v1/auth/me") return Task.FromResult(Json(profile));
            if (uri.StartsWith("/health/", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            if (uri == "/api/v1/imports/427" && request.Method == HttpMethod.Get)
            {
                lookups++;
                return Task.FromResult(Json(preview));
            }
            if (uri == "/api/v1/imports/427/commit")
            {
                keys.Add(request.Headers.GetValues("Idempotency-Key").Single());
                if (keys.Count == 1) return Task.FromException<HttpResponseMessage>(new HttpRequestException("Lost response"));
                return Task.FromResult(Json(preview with { Status = "committed" }));
            }
            throw new InvalidOperationException("Unexpected request " + uri);
        }));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile,
            pollIntervalMilliseconds: 150);
        using var confirm = new System.Windows.Forms.Timer { Interval = 50 };
        confirm.Tick += (_, _) =>
        {
            var window = FindWindow("#32770", "Xác nhận nhập danh mục");
            if (window != 0) SendMessage(window, 0x0111, 6, 0);
        };
        confirm.Start();
        var stage = 0;
        RunWithObservation(main, () =>
        {
            switch (stage)
            {
                case 0 when ConnectionText(main) == "Đã kết nối":
                    Find<Button>(main, "ImportsNavigation").PerformClick();
                    stage++;
                    break;
                case 1 when main.Controls.Find("CatalogImportPage", true).SingleOrDefault() is { } page:
                    page.GetType().GetMethod("ApplyBatch", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [preview]);
                    page.GetType().GetMethod("UpdateActions", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
                    stage++;
                    Find<Button>(main, "ImportCommit").PerformClick();
                    break;
                case 2 when keys.Count == 1 && Find<Label>(main, "BatchNotice").Text.Contains("Chưa xác định", StringComparison.Ordinal):
                    Assert.False(Find<Button>(main, "ImportCommit").Enabled);
                    stage++;
                    Find<Button>(main, "ImportCheckBatch").PerformClick();
                    break;
                case 3 when lookups == 1 && Find<Button>(main, "ImportCommit").Enabled:
                    stage++;
                    Find<Button>(main, "ImportCommit").PerformClick();
                    break;
                case 4 when keys.Count == 2 && Find<Label>(main, "BatchNotice").Text.Contains("thành công", StringComparison.Ordinal):
                    Assert.Equal(keys[0], keys[1]);
                    return true;
            }
            return false;
        });
    });

    [Fact]
    public Task OpeningPreviewDisplaysOriginalFileValues() => RunStaAsync(() =>
    {
        var profile = Profile with
        {
            RoleCodes = ["Admin"],
            PermissionCodes = ["CatalogRead", "CatalogWrite", "OpeningPost", "InventoryRead"]
        };
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/auth/me") return Task.FromResult(Json(profile));
            if (path.StartsWith("/health/", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            if (path == "/api/v1/products") return Task.FromResult(Json(new PagedResult<ProductResponse>([], 1, 200, 0)));
            if (path == "/api/v1/partners") return Task.FromResult(Json(new PagedResult<PartnerResponse>([], 1, 200, 0)));
            return Task.FromResult(Json(new PagedResult<CatalogItem>([], 1, 200, 0)));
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
                    Find<Button>(main, "InventoryNavigation").PerformClick();
                    stage++;
                    break;
                case 1 when main.Controls.Find("OpeningPage", true).SingleOrDefault() is { } page:
                    var parent = (TabPage)page.Parent!;
                    ((TabControl)parent.Parent!).SelectedTab = parent;
                    var original = new Dictionary<string, string> { ["productCode"] = "000123", ["quantityEntered"] = "2.5" };
                    var line = new OpeningPreviewLine(2, new OpeningLineRequest(OpeningKind.Stock), null, null,
                        [new OpeningLineError("productCode", "not_found")], original);
                    var result = new OpeningPreviewResponse(null, [line], new OpeningTotals(1, 0, 1, 0, 0, 0, 0, 0));
                    page.GetType().GetMethod("ApplyPreview", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [result]);
                    stage++;
                    break;
                case 2 when main.Controls.Find("OpeningPage", true).SingleOrDefault() is { } page:
                    var grid = Assert.Single(page.Controls.Find("BatchPreviewGrid", true).OfType<DataGridView>(), x => x.Visible);
                    Assert.Single(grid.Rows);
                    Assert.Contains("000123", Convert.ToString(grid.Rows[0].Cells[2].Value));
                    Assert.False(Find<Button>(main, "OpeningPost").Enabled);
                    Capture(main, "t07-opening-preview");
                    return true;
            }
            return false;
        });
    });

    [Fact]
    public Task ImportPreviewDisplaysErrorsAndDisablesWritesOffline() => RunStaAsync(() =>
    {
        var online = true;
        var profile = Profile with
        {
            RoleCodes = ["Admin"],
            PermissionCodes = ["CatalogRead", "CatalogWrite", "OpeningPost", "InventoryRead"]
        };
        var rows = new[]
        {
            new ImportRowResult(2, new Dictionary<string, string> { ["code"] = " 001 " },
                new Dictionary<string, string> { ["code"] = "001" }, []),
            new ImportRowResult(3, new Dictionary<string, string> { ["code"] = "" },
                new Dictionary<string, string> { ["code"] = "" }, [new("code", "required")])
        };
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            if (!online) return Task.FromException<HttpResponseMessage>(new HttpRequestException("Offline fixture"));
            var response = request.RequestUri!.AbsolutePath switch
            {
                "/api/v1/auth/me" => Json(profile),
                "/health/live" or "/health/ready" => new HttpResponseMessage(HttpStatusCode.OK),
                "/api/v1/imports" when request.Method == HttpMethod.Post =>
                    Json(new ImportResult(1, "units", "preview", new byte[8], 2, 1, 1, 0, 1, 0, rows)),
                var path => throw new InvalidOperationException("Unexpected request " + path)
            };
            return Task.FromResult(response);
        }));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile,
            pollIntervalMilliseconds: 150);
        main.WindowState = FormWindowState.Normal;
        main.Size = new Size(1366, 720);
        var path = Path.Combine(Path.GetTempPath(), "salesmanagement-t07-" + Guid.NewGuid().ToString("N") + ".csv");
        File.WriteAllText(path, "code,name\n001,Chai\n,Thùng\n");
        try
        {
            var stage = 0;
            RunWithObservation(main, () =>
            {
                switch (stage)
                {
                    case 0 when ConnectionText(main) == "Đã kết nối":
                        Find<Button>(main, "ImportsNavigation").PerformClick();
                        stage++;
                        break;
                    case 1 when main.Controls.Find("CatalogImportPage", true).SingleOrDefault() is { } page:
                        page.GetType().GetField("_file", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, path);
                        page.GetType().GetMethod("UpdateActions", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
                        Find<Button>(main, "ImportPreview").PerformClick();
                        stage++;
                        break;
                    case 2 when main.Controls.Find("BatchPreviewGrid", true).OfType<DataGridView>().Single().Rows.Count == 2:
                        var grid = Find<DataGridView>(main, "BatchPreviewGrid");
                        Assert.Contains("001", Convert.ToString(grid.Rows[0].Cells[2].Value));
                        Assert.False(Find<Button>(main, "ImportCommit").Enabled);
                        Find<CheckBox>(main, "BatchErrorsOnly").Checked = true;
                        Assert.Single(grid.Rows);
                        Capture(main, "t07-import-preview");
                        online = false;
                        stage++;
                        break;
                    case 3 when ConnectionText(main) != "Đã kết nối":
                        Assert.False(Find<Button>(main, "ImportCommit").Enabled);
                        Assert.False(Find<Button>(main, "ImportPreview").Enabled);
                        return true;
                }
                return false;
            });
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task ImportNavigationRequiresCatalogWrite() => RunStaAsync(() =>
    {
        var profile = Profile with { RoleCodes = ["Warehouse"], PermissionCodes = ["CatalogRead", "InventoryRead"] };
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/api/v1/auth/me"
                ? Json(profile) : new HttpResponseMessage(HttpStatusCode.OK))));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile);
        RunWithObservation(main, () =>
        {
            Assert.Empty(main.Controls.Find("ImportsNavigation", true));
            return true;
        });
    });
}
