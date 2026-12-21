using System.Net;
using System.ComponentModel;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Catalog;

internal sealed class CatalogEditor : Form
{
    private readonly TableLayoutPanel _fields = new()
    {
        Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Padding = new Padding(12)
    };
    private readonly Button _save = new() { Text = "&Lưu", AutoSize = true };
    private readonly Button _cancel = new() { Text = "&Đóng", DialogResult = DialogResult.Cancel, AutoSize = true };
    private readonly Button _refresh = new() { Text = "Tải lại &danh mục", Visible = false, AutoSize = true };
    private readonly Label _notice = new() { Dock = DockStyle.Top, AutoSize = true, ForeColor = Color.Firebrick };
    private readonly ErrorProvider _errors;
    private readonly string _subject;
    private readonly Dictionary<string, Control> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _lifetime;
    private CancellationTokenRegistration _closeOnCancellation;
    private bool _saving;

    internal CatalogEditor(string subject, bool editing, CancellationToken lifetime)
    {
        _subject = subject;
        Text = $"{(editing ? "Sửa" : "Thêm")} {subject}";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(690, 570);
        MinimumSize = new Size(400, 310);
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _errors = new ErrorProvider { ContainerControl = this, BlinkStyle = ErrorBlinkStyle.NeverBlink };
        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(10)
        };
        footer.Controls.AddRange([_cancel, _save, _refresh]);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(_fields);
        Controls.Add(scroll);
        Controls.Add(_notice);
        Controls.Add(footer);
        AcceptButton = _save;
        CancelButton = _cancel;
        _save.Click += async (_, _) => await SubmitAsync();
        _refresh.Click += (_, _) => { RefreshRequested = true; Close(); };
        FormClosing += (_, e) =>
        {
            if (_saving && !_lifetime.IsCancellationRequested && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = true;
        };
        Shown += (_, _) =>
        {
            _closeOnCancellation = _lifetime.Token.Register(() =>
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(() =>
                {
                    if (!IsDisposed) Close();
                });
            });
            if (Owner is not null)
            {
                var workArea = Screen.FromControl(Owner).WorkingArea;
                Size = new Size(Math.Min(Width, workArea.Width - 24), Math.Min(Height, workArea.Height - 24));
            }
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object, CancellationToken, Task>? SaveAsync { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object?>? BuildRequest { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object, bool>? ConfirmSave { get; set; }
    internal SessionExpiredException? Expired { get; private set; }
    internal bool RefreshRequested { get; private set; }

    internal T Add<T>(string field, string caption, T input) where T : Control
    {
        var row = _fields.RowCount++;
        _fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var label = new Label
        {
            Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 5, 8, 5)
        };
        input.Name = "CatalogField_" + field;
        input.AccessibleName = caption;
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(3, 4, 20, 4);
        _inputs.Add(field, input);
        _fields.Controls.Add(label, 0, row);
        _fields.Controls.Add(input, 1, row);
        return input;
    }

    internal TextBox TextField(string field, string caption, int max, string? initial = null, bool multiline = false) =>
        Add(field, caption, new TextBox
        {
            Text = initial ?? "", MaxLength = max, Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            Height = multiline ? 48 : 24
        });

    internal CheckBox Check(string field, string caption, bool initial) =>
        Add(field, caption, new CheckBox { Checked = initial, AutoSize = true });

    internal ComboBox Choice<T>(string field, string caption, IEnumerable<CatalogChoice<T>> options, T initial)
    {
        var combo = Add(field, caption, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        CatalogList<object>.BindChoices(combo, options);
        combo.SelectedItem = combo.Items.Cast<CatalogChoice<T>>()
            .FirstOrDefault(option => EqualityComparer<T>.Default.Equals(option.Value, initial));
        return combo;
    }

    internal static T? Selection<T>(ComboBox control) =>
        control.SelectedItem is CatalogChoice<T> choice ? choice.Value : default;

    internal string Required(TextBox input)
    {
        var value = input.Text.Trim();
        if (value.Length == 0) SetError(input, "Bắt buộc nhập.");
        return value;
    }

    internal static string? Optional(TextBox input) => string.IsNullOrWhiteSpace(input.Text) ? null : input.Text.Trim();

    internal void SetError(Control input, string message) => _errors.SetError(input, message);
    internal void ShowNotice(string message) => _notice.Text = message;

    internal void SetReadOnly()
    {
        Text = "Chi tiết " + _subject;
        _save.Visible = false;
        AcceptButton = _cancel;
        foreach (var input in _inputs.Values)
        {
            switch (input)
            {
                case TextBox box:
                    box.ReadOnly = true;
                    break;
                case ProductUnitEditor conversions:
                    conversions.SetReadOnly();
                    break;
                default:
                    input.Enabled = false;
                    break;
            }
        }
    }

    private async Task SubmitAsync()
    {
        if (_saving || BuildRequest is null || SaveAsync is null) return;
        _errors.Clear();
        _notice.Text = "";
        _refresh.Visible = false;
        var request = BuildRequest();
        var invalid = _inputs.Values.FirstOrDefault(input => _errors.GetError(input).Length > 0);
        if (invalid is not null || request is null)
        {
            _notice.Text = "Kiểm tra các trường được đánh dấu.";
            invalid?.Focus();
            return;
        }
        if (ConfirmSave?.Invoke(request) == false) return;

        _saving = true;
        _save.Enabled = _cancel.Enabled = _fields.Enabled = false;
        _notice.Text = "Đang lưu…";
        try
        {
            await SaveAsync(request, _lifetime.Token);
            _saving = false;
            if (!IsDisposed) DialogResult = DialogResult.OK;
        }
        catch (OperationCanceledException) when (IsDisposed || _lifetime.IsCancellationRequested)
        {
            _saving = false;
            if (!IsDisposed) Close();
        }
        catch (SessionExpiredException exception)
        {
            Expired = exception;
            _saving = false;
            Close();
        }
        catch (CatalogProblemException exception)
        {
            _notice.Text = exception.DisplayMessage;
            _refresh.Visible = exception.StatusCode == HttpStatusCode.Conflict;
            foreach (var field in exception.Fields)
            {
                var fieldName = field.Split('.', '[')[0];
                if (fieldName is "unitId" or "factorToBase" || fieldName == "barcode" && !_inputs.ContainsKey("barcode"))
                    fieldName = "units";
                if (_inputs.TryGetValue(fieldName, out var input))
                    SetError(input, exception.StatusCode == HttpStatusCode.Conflict ? "Kiểm tra giá trị bị xung đột." : "Dữ liệu không hợp lệ.");
            }
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            _notice.Text = ApiFailure.GetMessage(exception);
            if (exception is OperationCanceledException or HttpRequestException { StatusCode: null })
            {
                _notice.Text += " Hãy tải lại danh mục để kiểm tra giao dịch trước khi thử lưu lại.";
                _refresh.Visible = true;
            }
        }
        finally
        {
            _saving = false;
            if (!IsDisposed) _save.Enabled = _cancel.Enabled = _fields.Enabled = true;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _closeOnCancellation.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
            _errors.Dispose();
        }
        base.Dispose(disposing);
    }
}
