using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Authentication;

internal sealed class ChangePasswordDialog : Form
{
    private readonly SessionManager _session;
    private readonly TextBox _current = AuthenticationFields.PasswordBox("CurrentPassword", "Mật khẩu hiện tại");
    private readonly TextBox _newPassword = AuthenticationFields.PasswordBox("NewPassword", "Mật khẩu mới");
    private readonly TextBox _confirm = AuthenticationFields.PasswordBox("ConfirmPassword", "Xác nhận mật khẩu mới");
    private readonly Button _save = new() { Name = "SavePasswordButton", Text = "&Đổi mật khẩu", AutoSize = true };
    private readonly Button _cancel;
    private readonly Label _status = new() { Name = "PasswordStatus", AutoSize = true, Dock = DockStyle.Fill };
    private bool _busy;

    public ChangePasswordDialog(SessionManager session, bool required = false)
    {
        _session = session;
        Text = "Đổi mật khẩu";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        ClientSize = new Size(460, 320);
        AutoScroll = true;

        _cancel = new Button
        {
            Text = required ? "Đăng &xuất" : "&Hủy", DialogResult = DialogResult.Cancel, AutoSize = true
        };
        var layout = AuthenticationFields.CreateLayout();
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (required)
        {
            layout.Controls.Add(new Label
            {
                Text = "Bạn cần đổi mật khẩu để tiếp tục.", AutoSize = true, Margin = new Padding(3, 0, 3, 10)
            });
        }

        AuthenticationFields.AddField(layout, "Mật khẩu &hiện tại", _current);
        AuthenticationFields.AddField(layout, "Mật khẩu &mới (ít nhất 12 ký tự)", _newPassword);
        AuthenticationFields.AddField(layout, "Nhập &lại mật khẩu mới", _confirm);
        layout.Controls.Add(AuthenticationFields.CreateActions(_save, _cancel));
        layout.Controls.Add(_status);
        Controls.Add(layout);
        AcceptButton = _save;
        CancelButton = _cancel;

        _save.Click += async (_, _) => await ChangeAsync();
        FormClosing += (_, args) => args.Cancel = _busy;
    }

    public string ResultMessage { get; private set; } = string.Empty;

    private async Task ChangeAsync()
    {
        if (_busy)
        {
            return;
        }

        if (_current.TextLength == 0 || _newPassword.TextLength < 12 || _newPassword.Text != _confirm.Text)
        {
            _status.Text = "Nhập mật khẩu hiện tại và xác nhận đúng mật khẩu mới có ít nhất 12 ký tự.";
            return;
        }

        var request = new ChangePasswordRequest(_current.Text, _newPassword.Text);
        _current.Clear();
        _newPassword.Clear();
        _confirm.Clear();
        _busy = true;
        _current.Enabled = _newPassword.Enabled = _confirm.Enabled = _save.Enabled = _cancel.Enabled = false;
        _status.Text = "Đang gửi yêu cầu…";
        var result = DialogResult.None;
        try
        {
            await _session.ChangePasswordAsync(request);
            ResultMessage = "Đã đổi mật khẩu. Vui lòng đăng nhập lại.";
            result = DialogResult.OK;
        }
        catch (SessionExpiredException exception)
        {
            ResultMessage = ApiFailure.GetMessage(exception);
            result = DialogResult.Abort;
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            _status.Text = ApiFailure.GetMessage(exception);
        }
        finally
        {
            _busy = false;
            _current.Enabled = _newPassword.Enabled = _confirm.Enabled = _save.Enabled = _cancel.Enabled = true;
        }

        if (result != DialogResult.None)
        {
            DialogResult = result;
        }
    }
}
