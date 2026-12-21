using System.Globalization;
using System.Net;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Import;

internal interface IBatchConnection
{
    void UpdateConnection(bool connected);
}

internal abstract class BatchPage : UserControl, IBatchConnection
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Func<SessionExpiredException, Task> _expire;
    private readonly Label _notice = new() { Name = "BatchNotice", AutoSize = true, Padding = new Padding(4) };
    private bool _disposing;

    protected BatchPage(Func<SessionExpiredException, Task> expire)
    {
        _expire = expire;
        Dock = DockStyle.Fill;
        Padding = new Padding(8);
        BackColor = Color.White;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(Actions, 0, 0);
        layout.Controls.Add(Body, 0, 1);
        layout.Controls.Add(_notice, 0, 2);
        Controls.Add(layout);
    }

    protected bool Connected { get; private set; }
    protected bool Busy { get; private set; }
    protected FlowLayoutPanel Actions { get; } = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
    protected Panel Body { get; } = new() { Dock = DockStyle.Fill };

    public void UpdateConnection(bool connected)
    {
        if (Connected == connected) return;
        Connected = connected;
        UpdateActions();
    }

    protected abstract void UpdateActions();

    protected void ShowStatus(string message) => _notice.Text = message;
    protected Task ExpireAsync(SessionExpiredException expired) => _expire(expired);

    protected async Task RunAsync(Func<CancellationToken, Task> action, Action? uncertainWrite = null)
    {
        if (Busy || _disposing) return;
        Busy = true;
        UpdateActions();
        ShowStatus("Đang xử lý…");
        var cancellation = _lifetime.Token;
        try
        {
            await action(cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (SessionExpiredException exception)
        {
            if (!_disposing) await _expire(exception);
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception)
            || exception is IOException or UnauthorizedAccessException)
        {
            if (_disposing) return;
            if (uncertainWrite is not null && RequiresStatusCheck(exception))
            {
                uncertainWrite();
                ShowStatus("Chưa xác định kết quả gửi. Hãy tra cứu lô trước khi thử lại.");
            }
            else
            {
                ShowStatus(FailureMessage(exception));
            }
        }
        finally
        {
            Busy = false;
            if (!_disposing) UpdateActions();
        }
    }

    private static bool RequiresStatusCheck(Exception exception) =>
        exception is OperationCanceledException or InvalidDataException or System.Text.Json.JsonException
            or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError }
            or CatalogProblemException { Code: "stale_row_version" or "operation_concurrent" or "operation_duplicate"
                or "opening_batch_not_draft" or "import_already_committed" };

    private static string FailureMessage(Exception exception) => exception switch
    {
        CatalogProblemException { Code: { } code } problem =>
            BatchErrors.Translate(code) is { } translated && !translated.StartsWith("Dữ liệu không hợp lệ (", StringComparison.Ordinal)
                ? translated : problem.DisplayMessage,
        HttpRequestException { StatusCode: HttpStatusCode.RequestEntityTooLarge } => "Tệp vượt giới hạn dung lượng.",
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "Không tìm thấy lô tương ứng.",
        IOException when exception is not InvalidDataException => "Không thể đọc hoặc lưu tệp đã chọn.",
        UnauthorizedAccessException => "Không có quyền truy cập tệp đã chọn.",
        _ => ApiFailure.GetMessage(exception)
    };

    protected static Button Command(string name, string caption) => new() { Name = name, Text = caption, AutoSize = true };

    protected static Label Caption(string caption) => new()
    {
        Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 7, 3, 0)
    };

    protected static string Amount(decimal amount) => amount.ToString("#,0.######", CultureInfo.GetCultureInfo("vi-VN"));

    protected static Guid IdempotencyKey(long id, byte operation) =>
        // A batch has one immutable submission. Deriving its key preserves the key after closing the app.
        new(unchecked((int)id), unchecked((short)(id >> 32)), unchecked((short)(id >> 48)),
            0x53, 0x4D, 0x49, 0x4D, 0x50, 0x54, 0x07, operation);

    protected static bool Confirm(IWin32Window owner, string message, string title) =>
        MessageBox.Show(owner, message, title, MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposing)
        {
            _disposing = true;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
