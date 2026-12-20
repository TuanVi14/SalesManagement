using System.Net;
using System.Text.Json;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Authentication;

internal sealed class LoginForm : Form
{
    private readonly AuthenticationClient _client = new();
    private readonly TextBox _url = new() { AccessibleName = "Địa chỉ máy chủ HTTPS" };
    private readonly TextBox _username = new() { AccessibleName = "Tên đăng nhập", MaxLength = 100 };
    private readonly TextBox _password = PasswordBox("Mật khẩu");
    private readonly TextBox _current = PasswordBox("Mật khẩu hiện tại");
    private readonly TextBox _newPassword = PasswordBox("Mật khẩu mới");
    private readonly TextBox _confirmation = PasswordBox("Nhập lại mật khẩu mới");
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(460, 0), AccessibleName = "Trạng thái" };
    private readonly Button _health = new() { Text = "&Kiểm tra kết nối", AutoSize = true };
    private readonly Button _login = new() { Text = "Đăng &nhập", AutoSize = true };
    private readonly Button _change = new() { Text = "Đổi &mật khẩu", AutoSize = true };
    private readonly Button _logout = new() { Text = "Đăng &xuất", AutoSize = true };
    private readonly TableLayoutPanel _loginFields = CreateFields();
    private readonly TableLayoutPanel _sessionFields = CreateFields();
    private Uri? _endpoint;
    private SessionResponse? _session;
    private bool _busy;
    private bool _closing;

    public LoginForm()
    {
        Text = "Quản lý bán hàng";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(540, 440);
        MinimumSize = new Size(470, 420);
        AutoScroll = true;
        _url.Text = Environment.GetEnvironmentVariable("SALESMANAGEMENT_API_URL") ?? "https://localhost:7204";

        var layout = CreateFields();
        layout.Dock = DockStyle.Top;
        layout.Padding = new Padding(24);
        layout.Controls.Add(new Label { Text = "Tài khoản bán hàng", AutoSize = true, Margin = new Padding(3, 0, 3, 12) });
        AddField(layout, "Địa chỉ máy chủ &HTTPS", _url);
        layout.Controls.Add(_health);
        layout.Controls.Add(_loginFields);
        AddField(_loginFields, "&Tên đăng nhập", _username);
        AddField(_loginFields, "&Mật khẩu", _password);
        _loginFields.Controls.Add(_login);
        layout.Controls.Add(_sessionFields);
        AddField(_sessionFields, "Mật khẩu &hiện tại", _current);
        AddField(_sessionFields, "Mật khẩu &mới (ít nhất 12 ký tự)", _newPassword);
        AddField(_sessionFields, "Nhập &lại mật khẩu mới", _confirmation);
        var sessionButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        sessionButtons.Controls.AddRange([_change, _logout]);
        _sessionFields.Controls.Add(sessionButtons);
        layout.Controls.Add(_status);
        Controls.Add(layout);

        _url.TextChanged += (_, _) => SetStatus("Chưa kiểm tra kết nối.");
        _health.Click += async (_, _) => await RunAsync(CheckReadinessAsync);
        _login.Click += async (_, _) => await RunAsync(SignInAsync);
        _change.Click += async (_, _) => await RunAsync(ChangePasswordAsync);
        _logout.Click += async (_, _) => await RunAsync(SignOutAsync);
        FormClosing += SignOutOnClose;
        UpdateControls();
        SetStatus("Chưa kiểm tra kết nối.");
        Shown += (_, _) => _username.Focus();
    }

    private static TableLayoutPanel CreateFields()
    {
        var fields = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return fields;
    }

    private static TextBox PasswordBox(string accessibleName) =>
        new() { AccessibleName = accessibleName, UseSystemPasswordChar = true, MaxLength = 256 };

    private static void AddField(TableLayoutPanel panel, string caption, TextBox textBox)
    {
        panel.Controls.Add(new Label { Text = caption, AutoSize = true });
        textBox.Dock = DockStyle.Fill;
        textBox.Margin = new Padding(3, 3, 3, 9);
        panel.Controls.Add(textBox);
    }

    private async Task CheckReadinessAsync()
    {
        if (!TryReadEndpoint(out var endpoint))
        {
            return;
        }

        var status = await _client.CheckReadinessAsync(endpoint);
        SetStatus(status == HttpStatusCode.OK ? "Máy chủ sẵn sàng." : "Máy chủ chưa sẵn sàng.");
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

        var request = new LoginRequest(_username.Text.Trim(), _password.Text);
        _password.Clear();
        var session = await _client.LoginAsync(endpoint, request);
        if (session is null)
        {
            SetStatus("Không thể đăng nhập. Kiểm tra thông tin hoặc liên hệ quản trị viên.");
            return;
        }

        _endpoint = endpoint;
        _session = session;
        SetStatus(session.MustChangePassword ? "Bạn cần đổi mật khẩu trước khi tiếp tục." : "Đăng nhập thành công.");
    }

    private async Task ChangePasswordAsync()
    {
        if (_current.TextLength == 0 || _newPassword.TextLength < 12
            || !string.Equals(_newPassword.Text, _confirmation.Text, StringComparison.Ordinal))
        {
            SetStatus("Nhập mật khẩu hiện tại và xác nhận đúng mật khẩu mới có ít nhất 12 ký tự.");
            return;
        }

        var request = new ChangePasswordRequest(_current.Text, _newPassword.Text);
        ClearPasswords();
        var session = await GetUsableSessionAsync();
        if (session is null)
        {
            SetStatus("Phiên đã hết hạn. Vui lòng đăng nhập lại.");
            return;
        }

        var status = await _client.ChangePasswordAsync(_endpoint!, session.AccessToken, request);
        if (status == HttpStatusCode.NoContent)
        {
            EndSession();
            SetStatus("Đã đổi mật khẩu. Vui lòng đăng nhập lại.");
            return;
        }

        SetStatus(status == HttpStatusCode.Unauthorized
            ? "Không thể xác nhận mật khẩu hiện tại hoặc phiên đăng nhập."
            : "Máy chủ chưa chấp nhận mật khẩu mới.");
    }

    private async Task SignOutAsync()
    {
        try
        {
            var session = await GetUsableSessionAsync();
            if (session is not null)
            {
                var status = await _client.SignOutAsync(_endpoint!, session.AccessToken);
                if (status is not (HttpStatusCode.NoContent or HttpStatusCode.Unauthorized))
                {
                    SetStatus("Đã đóng phiên trên máy này. Máy chủ chưa xác nhận đăng xuất.");
                    return;
                }
            }

            SetStatus("Đã đăng xuất.");
        }
        finally
        {
            EndSession();
        }
    }

    private async Task<SessionResponse?> GetUsableSessionAsync()
    {
        if (_session is null || _session.AccessTokenExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(5))
        {
            return _session;
        }

        _session = await _client.RefreshAsync(_endpoint!, _session.RefreshToken);
        if (_session is null)
        {
            EndSession();
        }

        return _session;
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        UpdateControls();
        SetStatus("Đang kết nối máy chủ…");
        try
        {
            await action();
        }
        catch (HttpRequestException exception)
        {
            SetStatus(exception.HttpRequestError == HttpRequestError.SecureConnectionError
                ? "Không thể xác minh chứng chỉ HTTPS của máy chủ. Liên hệ quản trị viên."
                : exception.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Đã thử quá nhiều lần. Vui lòng đợi rồi thử lại."
                    : "Không thể hoàn tất yêu cầu với máy chủ.");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Máy chủ phản hồi quá chậm. Vui lòng thử lại.");
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidDataException)
        {
            SetStatus("Phản hồi của máy chủ không hợp lệ.");
        }
        finally
        {
            _busy = false;
            UpdateControls();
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
        SetStatus("Nhập địa chỉ HTTPS của máy chủ, ví dụ https://localhost:7204.");
        return false;
    }

    private void SetStatus(string status) => _status.Text = status;

    private void EndSession()
    {
        _session = null;
        _endpoint = null;
        ClearPasswords();
    }

    private void ClearPasswords()
    {
        _password.Clear();
        _current.Clear();
        _newPassword.Clear();
        _confirmation.Clear();
    }

    private void UpdateControls()
    {
        var signedIn = _session is not null;
        _url.Enabled = _health.Enabled = !_busy && !signedIn;
        _loginFields.Visible = !signedIn;
        _sessionFields.Visible = signedIn;
        _loginFields.Enabled = _sessionFields.Enabled = !_busy;
        AcceptButton = signedIn ? _change : _login;
        UseWaitCursor = _busy;
    }

    private async void SignOutOnClose(object? sender, FormClosingEventArgs e)
    {
        if (_closing || e.CloseReason == CloseReason.WindowsShutDown)
        {
            return;
        }

        if (_busy || _session is not null)
        {
            e.Cancel = true;
        }

        if (!_busy && _session is not null)
        {
            await RunAsync(SignOutAsync);
            _closing = true;
            Close();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _session = null;
            _client.Dispose();
        }

        base.Dispose(disposing);
    }
}
