using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Forms.Authentication;
using SalesManagement.Desktop.Forms.Catalog;
using SalesManagement.Desktop.Forms.Import;
using SalesManagement.Desktop.Forms.Payments;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Forms.Returning;
using SalesManagement.Desktop.Forms.Selling;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Dashboard;

public sealed partial class MainForm : Form
{
    private readonly AuthenticationClient? _client;
    private readonly SessionManager? _session;
    private readonly System.Windows.Forms.Timer _pollTimer = new();
    private readonly CancellationTokenSource _checks = new();
    private readonly Dictionary<string, Button> _moduleButtons = new(StringComparer.Ordinal);
    private readonly PurchasePostRecovery _purchaseRecovery = new();
    private readonly SalePostRecovery _saleRecovery;
    private readonly ReturnSessionRecovery _returnRecovery;
    private readonly PaymentRecovery _paymentRecovery;
    private IReadOnlyList<NavigationModule>? _visibleModules;
    private HashSet<string> _permissions = new(StringComparer.Ordinal);
    private short[] _paymentPurposes = [];
    private bool _openingAdmin;
    private string _selectedPage = "Overview";
    private bool _connectionFailed;
    private bool _connected;
    private bool _polling;
    private bool _passwordDialogOpen;
    private bool _ending;
    private bool _allowClose;
    private bool _resourcesDisposed;

    public MainForm() : this(new SalePostRecovery())
    {
    }

    private MainForm(SalePostRecovery saleRecovery, ReturnSessionRecovery? returnRecovery = null,
        PaymentRecovery? paymentRecovery = null)
    {
        _saleRecovery = saleRecovery;
        _returnRecovery = returnRecovery ?? new ReturnSessionRecovery();
        _paymentRecovery = paymentRecovery ?? new PaymentRecovery();
        InitializeComponent();
    }

    public MainForm(AuthenticationClient client, SessionManager session, SessionProfileResponse profile,
        int pollIntervalMilliseconds = 15000) : this(client, session, profile, new SalePostRecovery(), pollIntervalMilliseconds)
    {
    }

    internal MainForm(AuthenticationClient client, SessionManager session, SessionProfileResponse profile,
        SalePostRecovery saleRecovery, int pollIntervalMilliseconds = 15000, ReturnSessionRecovery? returnRecovery = null,
        PaymentRecovery? paymentRecovery = null)
        : this(saleRecovery, returnRecovery, paymentRecovery)
    {
        _client = client;
        _session = session;
        versionStatus.Text = $"v{typeof(MainForm).Assembly.GetName().Version?.ToString(3)}";
        ApplyProfile(profile);

        _pollTimer.Interval = pollIntervalMilliseconds;
        _pollTimer.Tick += async (_, _) => await PollAsync();
        Shown += async (_, _) => await PollAsync();
        changePasswordButton.Click += (_, _) => ChangePassword();
        signOutButton.Click += async (_, _) => await EndSessionAsync();
        FormClosing += OnSessionClosing;
    }

    internal string ReturnMessage { get; private set; } = "Đã đăng xuất.";

    private void ApplyProfile(SessionProfileResponse profile)
    {
        storeName.Text = profile.StoreName;
        accountName.Text = string.IsNullOrWhiteSpace(profile.DisplayName) || profile.DisplayName == profile.Username
            ? profile.Username
            : $"{profile.DisplayName} ({profile.Username})";
        roleName.Text = profile.RoleCodes.Count == 0
            ? "Chưa được gán vai trò"
            : string.Join(", ", profile.RoleCodes.Select(RoleCaption));
        accountStatus.Text = accountStatus.ToolTipText = profile.Username;

        var modules = NavigationCatalog.GetVisible(profile);
        var permissions = profile.PermissionCodes.ToHashSet(StringComparer.Ordinal);
        var isAdmin = profile.RoleCodes.Contains("Admin");
        var openingAdmin = isAdmin && permissions.Contains("OpeningPost");
        var paymentPurposes = PaymentUi.AllowedPurposes(isAdmin, permissions.Contains("CashReceiptPost"),
            permissions.Contains("CashExpensePost"));
        var permissionsChanged = !_permissions.SetEquals(permissions) || _openingAdmin != openingAdmin
            || !_paymentPurposes.SequenceEqual(paymentPurposes);
        _permissions = permissions;
        _openingAdmin = openingAdmin;
        _paymentPurposes = paymentPurposes;
        if (_visibleModules is null || !_visibleModules.SequenceEqual(modules))
        {
            _visibleModules = modules;
            RebuildMenu(modules);
            ShowPage(modules.FirstOrDefault(module => module.Key == _selectedPage) ?? modules[0]);
        }
        else if (permissionsChanged)
        {
            ShowPage(modules.First(module => module.Key == _selectedPage));
        }
    }

    private void RebuildMenu(IReadOnlyList<NavigationModule> modules)
    {
        navigation.SuspendLayout();
        DisposeChildren(navigation);
        _moduleButtons.Clear();
        foreach (var module in modules)
        {
            var button = new Button
            {
                Name = module.Key + "Navigation", AccessibleName = module.Caption, Text = module.Caption,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Padding = new Padding(7, 0, 0, 0),
                AutoSize = true, MinimumSize = LogicalSize(new Size(136, 32)), Margin = new Padding(0, 0, 0, 3)
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(34, 67, 105);
            button.Click += (_, _) => ShowPage(module);
            _moduleButtons.Add(module.Key, button);
            navigation.Controls.Add(button);
        }

        navigation.ResumeLayout();
    }

    private void ShowPage(NavigationModule module)
    {
        _selectedPage = module.Key;
        pageTitle.Text = module.Caption;
        foreach (var (key, button) in _moduleButtons)
        {
            button.BackColor = key == module.Key ? Color.FromArgb(36, 80, 131) : navigation.BackColor;
        }

        DisposeChildren(pageBody);
        var catalog = _session is not null && _permissions.Contains("CatalogRead")
            ? new CatalogPages(_session, _permissions.Contains("CatalogWrite"), _permissions.Contains("CostRead"),
                exception => EndSessionAsync(ApiFailure.GetMessage(exception), revoke: false)).Create(module.Key)
            : null;
        if (_session is not null && module.Key == "Inventory" && _openingAdmin)
        {
            var tabs = catalog as TabControl ?? new TabControl { Dock = DockStyle.Fill };
            var tab = new TabPage("Số dư đầu kỳ");
            tab.Controls.Add(new OpeningPage(_session, ExpireBatchSessionAsync));
            tabs.TabPages.Add(tab);
            catalog = tabs;
        }
        else if (_session is not null && module.Key == "Imports" && _permissions.Contains("CatalogWrite"))
        {
            catalog = new CatalogImportPage(_session, ExpireBatchSessionAsync);
        }
        else if (_session is not null && module.Key == "Purchasing" && _permissions.Contains("PurchasePost"))
        {
            catalog = new PurchasePage(_session, _purchaseRecovery, ExpireBatchSessionAsync);
        }
        else if (_session is not null && module.Key == "Sales" && _permissions.Contains("SalePost"))
        {
            catalog = new SalesPage(_session, _saleRecovery, ExpireBatchSessionAsync);
        }
        else if (_session is not null && module.Key == "Returns")
        {
            catalog = CreateReturns(_session);
        }
        else if (_session is not null && module.Key == "Cash")
        {
            catalog = CreatePayments(_session);
        }
        else if (_session is not null && module.Key == "Debt" && _permissions.Contains("DebtReadAll"))
        {
            catalog = CreateDebtLedgers(_session);
        }
        pageBody.Controls.Add(module.Key == "Overview" ? CreateDashboard() : catalog ?? new Label
        {
            Text = "Chức năng này chưa được triển khai.",
            AutoSize = true,
            ForeColor = Color.FromArgb(70, 84, 105),
            Dock = DockStyle.Top
        });
        NotifyBatchConnection(pageBody, _connected);
    }

    private TabControl CreateReturns(SessionManager session)
    {
        var tabs = new TabControl { Name = "ReturnKinds", Dock = DockStyle.Fill };
        var costRead = _permissions.Contains("CostRead");
        if (_permissions.Contains("SaleReturnPost"))
        {
            var sale = new TabPage("Trả hàng bán") { Name = "SaleReturnTab" };
            sale.Controls.Add(new ReturnPage(session, "sale", _returnRecovery.Sale, _permissions.Contains("CashExpensePost"),
                costRead, ExpireBatchSessionAsync));
            tabs.TabPages.Add(sale);
        }
        if (_permissions.Contains("PurchaseReturnPost"))
        {
            var purchase = new TabPage("Trả hàng mua") { Name = "PurchaseReturnTab" };
            purchase.Controls.Add(new ReturnPage(session, "purchase", _returnRecovery.Purchase, _permissions.Contains("CashReceiptPost"),
                costRead, ExpireBatchSessionAsync));
            tabs.TabPages.Add(purchase);
            if (_returnRecovery.Purchase.HasUnconfirmed && !_returnRecovery.Sale.HasUnconfirmed)
                tabs.SelectedTab = purchase;
        }
        return tabs;
    }

    private Task ExpireBatchSessionAsync(SessionExpiredException exception) =>
        EndSessionAsync(ApiFailure.GetMessage(exception), revoke: false);

    private TableLayoutPanel CreateDashboard()
    {
        var cards = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 3 };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        var metrics = new (string Caption, bool Allowed)[]
        {
            ("Doanh thu hôm nay", _permissions.Contains("SalePost") || _permissions.Contains("ProfitReport")),
            ("Số hóa đơn hôm nay", _permissions.Contains("SalePost") || _permissions.Contains("ProfitReport")),
            ("Công nợ phải thu", _permissions.Contains("DebtReadAll")),
            ("Công nợ phải trả", _permissions.Contains("DebtReadAll")),
            ("Hàng hóa sắp hết", _permissions.Contains("InventoryRead")),
            ("Giá trị tồn kho", _permissions.Contains("InventoryRead") && _permissions.Contains("CostRead"))
        };

        for (var index = 0; index < metrics.Length; index++)
        {
            var (caption, allowed) = metrics[index];
            var card = new TableLayoutPanel
            {
                AutoSize = true, ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, LogicalToDeviceUnits(8), LogicalToDeviceUnits(8)),
                Padding = new Padding(LogicalToDeviceUnits(10)), BackColor = Color.White
            };
            card.Controls.Add(new Label
            {
                Text = caption, Font = new Font(Font, FontStyle.Bold), AutoSize = true,
                ForeColor = Color.FromArgb(39, 63, 96)
            });
            card.Controls.Add(new Label
            {
                Text = allowed ? "—" : "Không có quyền xem", AutoSize = true, ForeColor = Color.FromArgb(70, 84, 105)
            });
            cards.Controls.Add(card, index % 2, index / 2);
        }

        return cards;
    }

    private async Task PollAsync()
    {
        if (_polling || _passwordDialogOpen || _ending)
        {
            return;
        }

        _polling = true;
        _pollTimer.Stop();
        try
        {
            if (DateTimeOffset.UtcNow >= _session!.ExpiresAtUtc)
            {
                throw new SessionExpiredException();
            }

            await UpdateConnectivityAsync();
            if (_connected && !_ending && !_passwordDialogOpen)
            {
                var profile = await _session.GetProfileAsync(_checks.Token);
                if (!_ending)
                {
                    ApplyProfile(profile);
                    RestoreCatalogConnection(pageBody);
                    ShowNotice(null);
                }
            }
        }
        catch (SessionExpiredException exception)
        {
            if (!_ending && !_passwordDialogOpen)
            {
                await EndSessionAsync(ApiFailure.GetMessage(exception), revoke: false);
            }
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!_ending)
            {
                // A profile failure does not redefine the result of the anonymous health checks.
                if (exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden })
                {
                    navigation.Enabled = false;
                    DisposeChildren(pageBody);
                    pageTitle.Text = "Phiên đăng nhập";
                    _visibleModules = null;
                }

                ShowNotice(ApiFailure.GetMessage(exception));
            }
        }
        finally
        {
            _polling = false;
            if (!_ending && !_passwordDialogOpen && !IsDisposed)
            {
                navigation.Enabled = _visibleModules is not null;
                _pollTimer.Start();
            }
        }
    }

    private async Task UpdateConnectivityAsync()
    {
        if (_connectionFailed)
        {
            connectionStatus.Text = "Đang kết nối lại…";
        }

        try
        {
            var health = await _client!.CheckHealthAsync(_session!.Endpoint, _checks.Token);
            _connected = health == HealthState.Ready;
            connectionStatus.Text = health switch
            {
                HealthState.Ready => "Đã kết nối",
                HealthState.NotReady => "Máy chủ chưa sẵn sàng",
                _ => "Mất kết nối"
            };
            ShowNotice(health switch
            {
                HealthState.Ready => null,
                HealthState.NotReady => "Máy chủ phản hồi nhưng dịch vụ dữ liệu chưa sẵn sàng.",
                _ => "Mất kết nối máy chủ."
            });
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!_ending)
            {
                _connected = false;
                connectionStatus.Text = "Mất kết nối";
                ShowNotice(ApiFailure.GetMessage(exception));
            }
        }
        finally
        {
            if (!_ending)
            {
                _connectionFailed = !_connected;
                NotifyBatchConnection(pageBody, _connected);
                lastChecked.Text = $"Kiểm tra: {DateTime.Now:HH:mm:ss}";
            }
        }
    }

    private void ShowNotice(string? message)
    {
        connectionNotice.Text = message ?? string.Empty;
        connectionNotice.Visible = message is not null;
    }

    private static void RestoreCatalogConnection(Control parent)
    {
        foreach (Control item in parent.Controls)
        {
            if (!item.Visible) continue;
            if (item is ICatalogPage catalog) catalog.RestoreConnection();
            else RestoreCatalogConnection(item);
        }
    }

    private static void NotifyBatchConnection(Control parent, bool connected)
    {
        foreach (Control item in parent.Controls)
        {
            if (item is IBatchConnection batch) batch.UpdateConnection(connected);
            else NotifyBatchConnection(item, connected);
        }
    }

    private static string RoleCaption(string code) => code switch
    {
        "Admin" => "Quản trị viên",
        "Cashier" => "Nhân viên bán hàng",
        "Warehouse" => "Nhân viên kho",
        _ => code
    };

    private async void ChangePassword()
    {
        _passwordDialogOpen = true;
        _pollTimer.Stop();
        try
        {
            using var dialog = new ChangePasswordDialog(_session!);
            if (dialog.ShowDialog(this) is DialogResult.OK or DialogResult.Abort)
            {
                await EndSessionAsync(dialog.ResultMessage, revoke: false);
            }
        }
        finally
        {
            _passwordDialogOpen = false;
            if (!_ending && !_polling)
            {
                _pollTimer.Start();
            }
        }
    }

    private void OnSessionClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        if (!_ending)
        {
            BeginInvoke(async () => await EndSessionAsync());
        }
    }

    private async Task EndSessionAsync(string? message = null, bool revoke = true)
    {
        if (_ending)
        {
            return;
        }

        _ending = true;
        _pollTimer.Stop();
        shell.Enabled = false;
        try
        {
            if (revoke)
            {
                // Let an in-flight rotation finish before cancelling the health loop or revoking the current session.
                await _session!.SignOutAsync();
            }
            else
            {
                await _session!.ClearLocalAsync();
            }

            ReturnMessage = message ?? "Đã đăng xuất.";
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            ReturnMessage = $"Đã đóng phiên trên máy này. Máy chủ chưa xác nhận đăng xuất. {ApiFailure.GetMessage(exception)}";
        }
        finally
        {
            _checks.Cancel();
            _allowClose = true;
            Close();
        }
    }

    private Size LogicalSize(Size size) => new(LogicalToDeviceUnits(size.Width), LogicalToDeviceUnits(size.Height));

    private static void DisposeChildren(Control parent)
    {
        while (parent.Controls.Count > 0)
        {
            parent.Controls[0].Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        {
            _resourcesDisposed = true;
            _pollTimer.Dispose();
            _checks.Cancel();
            _checks.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class ReturnSessionRecovery
{
    internal ReturnPostRecovery Sale { get; } = new();
    internal ReturnPostRecovery Purchase { get; } = new();
    internal bool HasUnconfirmed => Sale.HasUnconfirmed || Purchase.HasUnconfirmed;
}
