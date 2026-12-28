using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Forms.Payments;
using SalesManagement.Desktop.Forms.Selling;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Authentication;

public sealed class LoginForm : Form
{
    private readonly AuthenticationClient _client;
    private readonly Dictionary<(Uri Endpoint, string Store, string Username), SalePostRecovery> _saleRecoveries = new();
    private readonly Dictionary<(Uri Endpoint, string Store, string Username), ReturnSessionRecovery> _returnRecoveries = new();
    private readonly Dictionary<(Uri Endpoint, string Store, string Username), PaymentRecovery> _paymentRecoveries = new();
    private readonly TextBox _url = new() { Name = "ApiEndpoint", AccessibleName = "Địa chỉ máy chủ HTTPS" };
    private readonly TextBox _username = new() { Name = "Username", AccessibleName = "Tên đăng nhập", MaxLength = 100 };
    private readonly TextBox _password = AuthenticationFields.PasswordBox("Password", "Mật khẩu");
    private readonly Label _status = new() { Name = "LoginStatus", AutoSize = true, Dock = DockStyle.Fill };
    private readonly Button _health = new() { Name = "CheckConnectionButton", Text = "&Kiểm tra kết nối", AutoSize = true };
    private readonly Button _login = new() { Name = "SignInButton", Text = "Đăng &nhập", AutoSize = true };
    private bool _busy;

    public LoginForm() : this(new AuthenticationClient())
    {
    }

    public LoginForm(AuthenticationClient client)
    {
        _client = client;
        Text = "Quản lý bán hàng · Đăng nhập";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(500, 335);
        MinimumSize = new Size(420, 320);
        AutoScroll = true;
        _url.Text = Environment.GetEnvironmentVariable("SALESMANAGEMENT_API_URL") ?? string.Empty;

        var layout = AuthenticationFields.CreateLayout();
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = "Tài khoản bán hàng", AutoSize = true,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), Margin = new Padding(3, 0, 3, 12)
        });
        AuthenticationFields.AddField(layout, "Địa chỉ máy chủ &HTTPS", _url);
        AuthenticationFields.AddField(layout, "&Tên đăng nhập", _username);
        AuthenticationFields.AddField(layout, "&Mật khẩu", _password);
        layout.Controls.Add(AuthenticationFields.CreateActions(_login, _health));
        layout.Controls.Add(_status);
        Controls.Add(layout);
        AcceptButton = _login;

        _url.TextChanged += (_, _) => SetStatus("Chưa kiểm tra kết nối.");
        _health.Click += async (_, _) => await RunAsync(CheckReadinessAsync);
        _login.Click += async (_, _) => await RunAsync(SignInAsync);
        FormClosing += (_, args) => args.Cancel = _busy;
        Shown += (_, _) => FocusCredentials();
        SetStatus("Chưa kiểm tra kết nối.");
    }

    private async Task CheckReadinessAsync()
    {
        if (!TryReadEndpoint(out var endpoint))
        {
            return;
        }

        var status = await _client.CheckHealthAsync(endpoint);
        SetStatus(status switch
        {
            HealthState.Ready => "Máy chủ sẵn sàng.",
            HealthState.NotReady => "Máy chủ phản hồi nhưng dịch vụ dữ liệu chưa sẵn sàng.",
            _ => "Máy chủ không hoạt động tại địa chỉ đã nhập."
        });
    }

    private async Task SignInAsync()
    {
        if (!TryReadEndpoint(out var endpoint))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_username.Text) || _password.TextLength == 0)
        {
            SetStatus("Nhập tên đăng nhập và mật khẩu.");
            return;
        }

        var pendingLogin = StartSessionAsync(endpoint, new LoginRequest(_username.Text.Trim(), _password.Text));
        _password.Clear();
        var (session, requiresPasswordChange) = await pendingLogin;

        if (requiresPasswordChange)
        {
            using var dialog = new ChangePasswordDialog(session, required: true);
            var result = dialog.ShowDialog(this);
            if (result is DialogResult.OK or DialogResult.Abort)
            {
                SetStatus(dialog.ResultMessage);
            }
            else
            {
                try
                {
                    await session.SignOutAsync();
                    SetStatus("Đã đăng xuất. Bạn cần đổi mật khẩu khi đăng nhập lại.");
                }
                catch (Exception exception) when (ApiFailure.IsExpected(exception))
                {
                    SetStatus($"Đã đóng phiên trên máy này. Máy chủ chưa xác nhận đăng xuất. {ApiFailure.GetMessage(exception)}");
                }
            }

            return;
        }

        SessionProfileResponse profile;
        try
        {
            profile = await session.GetProfileAsync();
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            try
            {
                await session.SignOutAsync();
            }
            catch (Exception signOutError) when (ApiFailure.IsExpected(signOutError))
            {
                SetStatus($"{ApiFailure.GetMessage(exception)} Máy chủ chưa xác nhận đóng phiên.");
                return;
            }

            throw;
        }

        var recoveryScope = (endpoint, profile.StoreName, profile.Username);
        var saleRecovery = _saleRecoveries.GetValueOrDefault(recoveryScope) ?? new SalePostRecovery();
        var returnRecovery = _returnRecoveries.GetValueOrDefault(recoveryScope) ?? new ReturnSessionRecovery();
        var paymentRecovery = _paymentRecoveries.GetValueOrDefault(recoveryScope) ?? new PaymentRecovery();
        using var main = new MainForm(_client, session, profile, saleRecovery, returnRecovery: returnRecovery,
            paymentRecovery: paymentRecovery);
        Hide();
        try
        {
            main.ShowDialog();
            SetStatus(main.ReturnMessage);
        }
        finally
        {
            if (saleRecovery.DocumentId is not null || saleRecovery.NewDraftUnconfirmed)
                _saleRecoveries[recoveryScope] = saleRecovery;
            else
                _saleRecoveries.Remove(recoveryScope);
            if (returnRecovery.HasUnconfirmed)
                _returnRecoveries[recoveryScope] = returnRecovery;
            else
                _returnRecoveries.Remove(recoveryScope);
            if (paymentRecovery.HasUnconfirmed)
                _paymentRecoveries[recoveryScope] = paymentRecovery;
            else
                _paymentRecoveries.Remove(recoveryScope);
            Show();
        }
    }

    private async Task<(SessionManager Session, bool RequiresPasswordChange)> StartSessionAsync(
        Uri endpoint, LoginRequest request)
    {
        var tokens = await _client.LoginAsync(endpoint, request);
        return (new SessionManager(_client, endpoint, tokens), tokens.MustChangePassword);
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        ToggleControls(false);
        SetStatus("Đang kết nối máy chủ…");
        try
        {
            await action();
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            SetStatus(ApiFailure.GetMessage(exception));
        }
        finally
        {
            _busy = false;
            ToggleControls(true);
            FocusCredentials();
        }
    }

    private bool TryReadEndpoint(out Uri endpoint)
    {
        if (AuthenticationClient.TryParseEndpoint(_url.Text, out var parsed) && parsed is not null)
        {
            endpoint = parsed;
            return true;
        }

        endpoint = null!;
        SetStatus("Nhập địa chỉ HTTPS của máy chủ do quản trị viên cung cấp.");
        return false;
    }

    private void SetStatus(string status) => _status.Text = status;

    private void ToggleControls(bool enabled)
    {
        _url.Enabled = _health.Enabled = _login.Enabled = _username.Enabled = _password.Enabled = enabled;
        UseWaitCursor = !enabled;
    }

    private void FocusCredentials()
    {
        if (_url.TextLength == 0)
        {
            _url.Focus();
        }
        else if (_username.TextLength == 0)
        {
            _username.Focus();
        }
        else
        {
            _password.Focus();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _client.Dispose();
        }

        base.Dispose(disposing);
    }
}
