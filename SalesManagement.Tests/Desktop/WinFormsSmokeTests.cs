using System.Drawing.Imaging;
using System.Net;
using System.Runtime.InteropServices;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Forms.Authentication;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Services.Authentication;
using Xunit.Abstractions;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;
using FormsTimer = System.Windows.Forms.Timer;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests(ITestOutputHelper output)
{
    private static readonly string[] CashierModules =
        ["Overview", "Sales", "Returns", "Products", "Partners", "Inventory", "Cash"];
    private static readonly string[] WarehouseModules =
        ["Overview", "Purchasing", "Returns", "Products", "Partners", "Inventory"];
    private static readonly string[] AdminModules =
        ["Overview", "Sales", "Purchasing", "Returns", "Products", "Partners", "Inventory", "Debt",
            "Cash", "Reports", "System"];
    private static bool _initialized;
    private static readonly nint PerMonitorV2 = -4;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetThreadDpiAwarenessContext(nint dpiContext);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    [Theory]
    [InlineData(100)]
    [InlineData(125)]
    [InlineData(150)]
    public Task CompactLayoutKeepsActionsReachableByKeyboard(int scaling) => RunStaAsync(() =>
    {
        var profile = Profile with
        {
            Username = new string('N', 100),
            DisplayName = string.Concat(Enumerable.Repeat("Nguyễn Thị Minh Ánh ", 7)),
            StoreName = string.Concat(Enumerable.Repeat("Cửa hàng Đồ gia dụng Ánh Dương ", 7)),
            RoleCodes = ["Admin"],
            PermissionCodes = ["SalePost", "PurchasePost", "SaleReturnPost", "CatalogRead", "InventoryRead",
                "DebtReadAll", "CashReceiptPost", "ProfitReport", "UserAdmin", "CostRead"]
        };
        using var transport = new AuthenticationClient(new TestHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath == "/api/v1/auth/me" ? Json(profile) : new HttpResponseMessage(HttpStatusCode.OK))));
        using var login = new LoginForm(transport);
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile);
        var physical = Environment.GetEnvironmentVariable("SALESMANAGEMENT_TEST_DISPLAY_SCALE") == scaling.ToString();
        if (!physical)
        {
            // Model the available logical space at each scale without changing monitor settings.
            main.WindowState = FormWindowState.Normal;
            main.Size = new Size(136600 / scaling, 72800 / scaling);
        }

        RunWithObservation(login, () =>
        {
            AssertTabTraversal(login, "ApiEndpoint", "Username", "Password", "SignInButton", "CheckConnectionButton");
            if (physical)
            {
                AssertPhysicalDisplay(login, scaling);
                Capture(login, $"t05-2-login-{scaling}pct");
            }

            main.Show();
            if (physical)
            {
                AssertPhysicalDisplay(main, scaling);
            }

            var changePassword = Find<Button>(main, "ChangePasswordButton");
            var signOut = Find<Button>(main, "SignOutButton");
            Assert.True(changePassword.CanSelect && signOut.CanSelect);
            var storeName = Find<Label>(main, "StoreName");
            var accountName = Find<Label>(main, "AccountName");
            Assert.True(storeName.AutoEllipsis && accountName.AutoEllipsis);
            Assert.Equal(profile.StoreName, storeName.Text);
            Assert.Contains(profile.DisplayName, accountName.Text);
            Assert.False(storeName.Bounds.IntersectsWith(changePassword.Bounds));
            Assert.False(accountName.Bounds.IntersectsWith(signOut.Bounds));
            Assert.False(changePassword.Bounds.IntersectsWith(signOut.Bounds));
            var title = Find<Label>(main, "PageTitle");
            Assert.Equal("Tổng quan", title.Text);
            var navigation = Find<FlowLayoutPanel>(main, "Navigation");
            AssertModules(main, AdminModules);
            AssertTabTraversal(main, AdminModules.Select(module => module + "Navigation")
                .Concat([changePassword.Name, signOut.Name]).ToArray());
            Assert.True(navigation.CanSelect || navigation.Controls.OfType<Button>().All(button => button.CanSelect));
            var status = Find<StatusStrip>(main, "MainStatusBar");
            foreach (ToolStripItem item in status.Items)
            {
                Assert.Equal(ToolStripItemPlacement.Main, item.Placement);
                Assert.True(status.ClientRectangle.Contains(item.Bounds), $"Status item {item.Name} exceeds its viewport.");
            }

            if (physical)
            {
                Capture(main, $"t05-2-main-{scaling}pct");
            }

            return true;
        });
    });

    private void AssertPhysicalDisplay(Form form, int scaling)
    {
        var display = Screen.FromControl(form);
        var nativeDpi = GetDpiForWindow(form.Handle);
        output.WriteLine($"{form.GetType().Name}: monitor {display.Bounds.Width}×{display.Bounds.Height}, " +
            $"working area {display.WorkingArea.Width}×{display.WorkingArea.Height}, WinForms DPI {form.DeviceDpi}, Windows DPI {nativeDpi}.");
        Assert.Equal(new Size(1366, 768), display.Bounds.Size);
        Assert.Equal((uint)(96 * scaling / 100), nativeDpi);
        Assert.Equal(96 * scaling / 100, form.DeviceDpi);
    }

    private static void AssertTabTraversal(Form form, params string[] expected)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        for (var step = 0; step < expected.Length; step++)
        {
            Assert.True(form.SelectNextControl(form.ActiveControl, forward: true, tabStopOnly: true,
                nested: true, wrap: true));
            ContainerControl active = form;
            while (active.ActiveControl is ContainerControl nested)
            {
                active = nested;
            }
            visited.Add(active.ActiveControl!.Name);
        }

        Assert.Equal(expected.Order(), visited.Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SignInShowsMainFormThenLogoutOrRevocationReturnsToLogin(bool revoked) => RunStaAsync(() =>
    {
        var loginCount = 0;
        var logoutCount = 0;
        var profileCount = 0;
        var allowRevocation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var api = new AuthenticationClient(new TestHandler(async (request, cancellationToken) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/v1/auth/login" => ++loginCount == 1
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : Json(FreshTokens()),
                "/api/v1/auth/me" when !revoked || ++profileCount == 1 => Json(Profile),
                "/api/v1/auth/me" => await RevokedProfileAsync(cancellationToken),
                "/api/v1/auth/refresh" when revoked => new HttpResponseMessage(HttpStatusCode.Unauthorized),
                "/api/v1/auth/logout" => CountLogout(),
                "/health/live" or "/health/ready" => new HttpResponseMessage(HttpStatusCode.OK),
                var path => throw new InvalidOperationException("Unexpected fixture request " + path)
            }));
        using var login = new LoginForm(api);
        var stage = 0;
        RunWithObservation(login, () =>
        {
            switch (stage)
            {
                case 0 when login.Visible:
                    Find<TextBox>(login, "ApiEndpoint").Text = Endpoint.AbsoluteUri;
                    Find<TextBox>(login, "Username").Text = "QA";
                    var password = Find<TextBox>(login, "Password");
                    Assert.True(password.UseSystemPasswordChar);
                    if (!revoked)
                    {
                        Capture(login, "login-form");
                    }
                    password.Text = "invalid-fixture-password";
                    stage++;
                    Find<Button>(login, "SignInButton").PerformClick();
                    break;
                case 1 when loginCount == 1 && Find<Button>(login, "SignInButton").Enabled:
                    Assert.Empty(Application.OpenForms.OfType<MainForm>());
                    Assert.Contains("xác thực", Find<Label>(login, "LoginStatus").Text, StringComparison.OrdinalIgnoreCase);
                    Find<TextBox>(login, "Password").Text = "fixture-password";
                    stage++;
                    Find<Button>(login, "SignInButton").PerformClick();
                    break;
                case 2 when Application.OpenForms.OfType<MainForm>().SingleOrDefault() is { Visible: true } main:
                    Assert.False(login.Visible);
                    Assert.Equal(Profile.StoreName, Find<Control>(main, "StoreName").Text);
                    AssertModules(main, CashierModules);
                    stage++;
                    if (revoked)
                    {
                        allowRevocation.TrySetResult();
                    }
                    else
                    {
                        Capture(main, "main-form-cashier");
                        Find<Button>(main, "SignOutButton").PerformClick();
                    }

                    break;
                case 3 when login.Visible:
                    Assert.Empty(Application.OpenForms.OfType<MainForm>());
                    Assert.Empty(Find<TextBox>(login, "Password").Text);
                    Assert.Equal(revoked ? 0 : 1, logoutCount);
                    Assert.Contains(revoked ? "hết hiệu lực" : "Đã đăng xuất",
                        Find<Label>(login, "LoginStatus").Text, StringComparison.OrdinalIgnoreCase);
                    return true;
            }

            return false;
        });

        HttpResponseMessage CountLogout()
        {
            logoutCount++;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        async Task<HttpResponseMessage> RevokedProfileAsync(CancellationToken cancellationToken)
        {
            await allowRevocation.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }
    });

    [Fact]
    public Task MainFormNavigatesByPermissionAndReportsConnectionRecovery() => RunStaAsync(() =>
    {
        var mode = 0;
        var activeRequests = 0;
        var overlapping = 0;
        var permissions = new[]
        {
            "CatalogRead", "CatalogWrite", "SalePost", "SaleReturnPost", "PurchasePost", "PurchaseReturnPost",
            "InventoryRead", "InventoryCountDraft", "InventoryAdjustPost", "OpeningPost", "CashReceiptPost",
            "CashExpensePost", "DebtReadAll", "CashReport", "ProfitReport", "CostRead", "UserAdmin",
            "BackupManage", "AuditRead", "SettingsWrite", "VoidDocument"
        };
        var fullProfile = Profile with { RoleCodes = ["Admin"], PermissionCodes = permissions };
        using var api = new AuthenticationClient(new TestHandler(async (request, ct) =>
        {
            if (Interlocked.Increment(ref activeRequests) > 1)
            {
                Interlocked.Increment(ref overlapping);
            }

            try
            {
                await Task.Delay(90, ct);
                return request.RequestUri!.AbsolutePath switch
                {
                    "/api/v1/auth/me" => Json(fullProfile),
                    "/health/live" or "/health/ready" => Volatile.Read(ref mode) == 1
                        ? throw new HttpRequestException(HttpRequestError.ConnectionError)
                        : new HttpResponseMessage(HttpStatusCode.OK),
                    "/api/v1/auth/logout" => new HttpResponseMessage(HttpStatusCode.NoContent),
                    "/api/v1/documents" => Json(new { items = Array.Empty<object>(), page = 1, pageSize = 50, totalCount = 0 }),
                    var path => throw new InvalidOperationException("Unexpected fixture request " + path)
                };
            }
            finally
            {
                Interlocked.Decrement(ref activeRequests);
            }
        }));
        var session = new SessionManager(api, Endpoint, FreshTokens());
        using var main = new MainForm(api, session, fullProfile, 50);
        main.WindowState = FormWindowState.Normal;
        main.Size = new Size(1366, 768);
        var stage = 0;
        RunWithObservation(main, () =>
        {
            var connection = ConnectionText(main);
            switch (stage)
            {
                case 0 when main.Visible && connection.Contains("Đã kết nối", StringComparison.OrdinalIgnoreCase):
                    var display = Screen.FromControl(main);
                    output.WriteLine($"Monitor bounds {display.Bounds}, form {main.Size}, DPI {main.DeviceDpi}.");
                    AssertModules(main, AdminModules);
                    Assert.Equal(6, EnumerateControls(main.Controls).OfType<Label>().Count(label => label.Text == "—"));
                    Capture(main, "dashboard-admin");
                    Find<Button>(main, "SalesNavigation").PerformClick();
                    Assert.Contains("Bán hàng", Find<Control>(main, "PageTitle").Text);
                    Find<Button>(main, "OverviewNavigation").PerformClick();
                    Assert.Contains("Tổng quan", Find<Control>(main, "PageTitle").Text);
                    Volatile.Write(ref mode, 1);
                    stage++;
                    break;
                case 1 when connection.Contains("Mất kết nối", StringComparison.OrdinalIgnoreCase):
                    Capture(main, "main-form-offline");
                    Volatile.Write(ref mode, 2);
                    stage++;
                    break;
                case 2 when connection.Contains("Đã kết nối", StringComparison.OrdinalIgnoreCase):
                    Assert.Equal(0, Volatile.Read(ref overlapping));
                    return true;
            }

            return false;
        });
    });

    [Fact]
    public Task WarehouseMenuUsesPermissionsRatherThanRoleName() => RunStaAsync(() =>
    {
        var profile = Profile with
        {
            RoleCodes = ["Warehouse"],
            PermissionCodes = ["CatalogRead", "InventoryRead", "InventoryCountDraft", "PurchasePost", "PurchaseReturnPost"]
        };
        Assert.Equal(WarehouseModules, NavigationCatalog.GetVisible(profile with { RoleCodes = ["Admin"] })
            .Select(module => module.Key));
        using var api = new AuthenticationClient(new TestHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath == "/api/v1/auth/me" ? Json(profile) : new HttpResponseMessage(HttpStatusCode.OK))));
        using var main = new MainForm(api, new SessionManager(api, Endpoint, FreshTokens()), profile);
        RunWithObservation(main, () =>
        {
            AssertModules(main, WarehouseModules);
            Capture(main, "main-form-warehouse");
            return true;
        });
    });

    private static void AssertModules(Form main, IEnumerable<string> visible)
    {
        foreach (var module in AdminModules)
        {
            var buttons = main.Controls.Find(module + "Navigation", searchAllChildren: true);
            Assert.Equal(visible.Contains(module, StringComparer.Ordinal),
                buttons.OfType<Button>().Any(button => button.Visible && button.Enabled));
        }
    }

    private static string ConnectionText(Form main)
    {
        var control = main.Controls.Find("ConnectionStatus", searchAllChildren: true).SingleOrDefault();
        return control?.Text ?? FindStatusItem(main.Controls).Text ?? "";
    }

    private static ToolStripItem FindStatusItem(Control.ControlCollection children)
    {
        var items = EnumerateControls(children).OfType<ToolStrip>().SelectMany(strip => strip.Items.Cast<ToolStripItem>());
        return Assert.Single(items, item => item.Name == "ConnectionStatus");
    }

    private static IEnumerable<Control> EnumerateControls(Control.ControlCollection children)
    {
        foreach (Control child in children)
        {
            yield return child;
            foreach (var descendant in EnumerateControls(child.Controls))
            {
                yield return descendant;
            }
        }
    }

    private static T Find<T>(Form form, string name) where T : Control =>
        Assert.IsAssignableFrom<T>(Assert.Single(form.Controls.Find(name, searchAllChildren: true)));

    private static Task RunStaAsync(Action run)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                if (!_initialized)
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                    Application.SetDefaultFont(new Font("Segoe UI", 9F));
                    _initialized = true;
                }

                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SALESMANAGEMENT_TEST_DISPLAY_SCALE")))
                {
                    run();
                }
                else
                {
                    // VSTest may have set the process DPI mode before WinForms initialized.
                    var previousContext = SetThreadDpiAwarenessContext(PerMonitorV2);
                    if (previousContext == 0)
                    {
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    }

                    try
                    {
                        run();
                    }
                    finally
                    {
                        SetThreadDpiAwarenessContext(previousContext);
                    }
                }
                completion.SetResult();
            }
            catch (Exception failure)
            {
                completion.SetException(failure);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task.WaitAsync(TimeSpan.FromSeconds(35));
    }

    private static void RunWithObservation(Form root, Func<bool> observe)
    {
        var finished = false;
        Exception? failure = null;
        using var timer = new FormsTimer { Interval = 75 };
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        timer.Tick += (_, _) =>
        {
            try
            {
                if (!observe() && elapsed.Elapsed < TimeSpan.FromSeconds(25))
                {
                    return;
                }

                finished = elapsed.Elapsed < TimeSpan.FromSeconds(25);
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            timer.Stop();
            Application.ExitThread();
        };
        timer.Start();
        Application.Run(root);
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        Assert.True(finished, "The WinForms flow did not reach its expected state.");
    }

    private static void Capture(Form form, string filename)
    {
        var folder = Environment.GetEnvironmentVariable("SALESMANAGEMENT_TEST_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        form.Refresh();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        bitmap.Save(Path.Combine(folder, filename + ".png"), ImageFormat.Png);
    }
}
