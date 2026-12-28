using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Desktop.Forms.Import;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Purchasing;

internal sealed class PurchasePage : UserControl, IBatchConnection
{
    internal const string Route = "documents";
    private const int PageSize = 50;
    private readonly SessionManager _session;
    private readonly Func<SessionExpiredException, Task> _expire;
    private readonly PurchasePostRecovery _recovery;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TextBox _search = new()
    {
        Name = "PurchaseSearch", AccessibleName = "Tìm hóa đơn mua", PlaceholderText = "Số hóa đơn, mã hoặc tên NCC", Width = 220, MaxLength = 250
    };
    private readonly ComboBox _status = new() { AccessibleName = "Trạng thái", Width = 125, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker _from = FilterDate("Từ ngày");
    private readonly DateTimePicker _to = FilterDate("Đến ngày");
    private readonly Button _find = PurchaseUi.Button("PurchaseFind", "&Tìm");
    private readonly Button _add = PurchaseUi.Button("PurchaseAdd", "&Lập hóa đơn");
    private readonly Button _open = PurchaseUi.Button("PurchaseOpen", "&Mở hóa đơn");
    private readonly Button _recover = PurchaseUi.Button("PurchaseRecover", "Tra cứu ghi &sổ");
    private readonly Button _previous = PurchaseUi.Button("PurchasePrevious", "Trang t&rước");
    private readonly Button _next = PurchaseUi.Button("PurchaseNext", "Trang sa&u");
    private readonly Label _notice = new() { Name = "PurchaseNotice", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly DataGridView _grid = new()
    {
        Name = "PurchaseList", AccessibleName = "Danh sách hóa đơn mua", Dock = DockStyle.Fill, ReadOnly = true,
        RowHeadersVisible = false, BackgroundColor = Color.White, MultiSelect = false, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private PurchaseEditor? _editor;
    private int _page = 1;
    private long _total;
    private string _filter = "";
    private bool _connected;
    private bool _busy;
    private bool _loaded;

    internal PurchasePage(SessionManager session, PurchasePostRecovery recovery, Func<SessionExpiredException, Task> expire)
    {
        _session = session;
        _recovery = recovery;
        _expire = expire;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Name = "PurchasePage";
        _status.Items.AddRange(["Mọi trạng thái", "Nháp", "Đã ghi sổ"]);
        _status.SelectedIndex = 0;
        foreach (var heading in new[] { "Số / ID", "Ngày mua", "Nhà cung cấp", "Trạng thái", "Tổng tiền (đ)", "Đã trả (đ)", "Phải trả (đ)" })
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = heading, SortMode = DataGridViewColumnSortMode.NotSortable });

        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange([_search, _status, PurchaseUi.Label("Từ"), _from, PurchaseUi.Label("Đến"), _to, _find, _add, _open, _recover]);
        var foot = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        foot.Controls.AddRange([_previous, _next, _notice]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(foot, 0, 2);
        Controls.Add(layout);

        _find.Click += async (_, _) => await FindAsync();
        _search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await FindAsync();
        };
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await OpenSelectedAsync(); };
        _grid.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await OpenSelectedAsync();
        };
        _grid.SelectionChanged += (_, _) => UpdateActions();
        _add.Click += async (_, _) => await OpenAsync(null);
        _open.Click += async (_, _) => await OpenSelectedAsync();
        _recover.Click += async (_, _) => await OpenAsync(_recovery.DocumentId);
        _previous.Click += async (_, _) => { _page--; await ReloadAsync(); };
        _next.Click += async (_, _) => { _page++; await ReloadAsync(); };
        UpdateActions();
    }

    public async void UpdateConnection(bool connected)
    {
        _connected = connected;
        _editor?.UpdateConnection(connected);
        UpdateActions();
        if (connected && !_loaded && Visible) await ReloadAsync();
    }

    private static DateTimePicker FilterDate(string name) => new()
    {
        Name = name, AccessibleName = name, ShowCheckBox = true, Checked = false,
        Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Width = 115
    };

    private Task FindAsync()
    {
        if (_from.Checked && _to.Checked && _from.Value.Date > _to.Value.Date)
        {
            _notice.Text = "Ngày kết thúc phải từ ngày bắt đầu trở đi.";
            return Task.CompletedTask;
        }
        _filter = "&search=" + Uri.EscapeDataString(_search.Text.Trim());
        if (_status.SelectedIndex > 0) _filter += $"&status={_status.SelectedIndex - 1}";
        if (_from.Checked) _filter += FormattableString.Invariant($"&fromDate={_from.Value:yyyy-MM-dd}");
        if (_to.Checked) _filter += FormattableString.Invariant($"&toDate={_to.Value:yyyy-MM-dd}");
        _page = 1;
        return ReloadAsync();
    }

    private Task ReloadAsync() => RunAsync(LoadRowsAsync);

    private async Task LoadRowsAsync(CancellationToken ct)
    {
        var data = await PurchaseUi.RequestAsync<PagedResult<PurchaseDocumentResponse>>(_session, HttpMethod.Get,
            $"{Route}?docType=purchase&page={_page}&pageSize={PageSize}{_filter}", null, ct);
        ct.ThrowIfCancellationRequested();
        _total = data.TotalCount;
        _grid.Rows.Clear();
        foreach (var row in data.Items)
            _grid.Rows[_grid.Rows.Add(row.Number ?? $"Nháp #{row.Id}", row.BusinessDate.ToString("dd/MM/yyyy"),
                row.PartnerName ?? "", PurchaseUi.Status(row.Status), PurchaseUi.Amount(row.Total), PurchaseUi.Amount(row.PaidAmount),
                PurchaseUi.Amount(row.OutstandingAmount))].Tag = row.Id;
        _loaded = true;
        _notice.Text = _recovery.DocumentId is { } pending ? $"Cần tra cứu kết quả ghi sổ hóa đơn #{pending}."
            : _recovery.NewDraftUnconfirmed ? "Chưa xác định nháp mới. Đối chiếu danh sách; không lập lại. Sau khi đối chiếu, đăng nhập lại để tiếp tục."
            : _total == 0 ? "Không tìm thấy hóa đơn." : $"Trang {_page} · {_total:N0} hóa đơn";
    }

    private Task OpenSelectedAsync() => _grid.CurrentRow?.Tag is long id ? OpenAsync(id) : Task.CompletedTask;

    private Task OpenAsync(long? id) => RunAsync(async ct =>
    {
        if (id is null && (_recovery.DocumentId is not null || _recovery.NewDraftUnconfirmed)) return;
        var document = id is null ? null : await PurchaseUi.RequestAsync<PurchaseDocumentResponse>(_session,
            HttpMethod.Get, $"{Route}/{id}", null, ct);
        ct.ThrowIfCancellationRequested();
        if (document is not null && _recovery.DocumentId == id)
            _recovery.DocumentId = null;
        using var editor = new PurchaseEditor(_session, _recovery, document, ct);
        _editor = editor;
        try
        {
            editor.UpdateConnection(_connected);
            editor.ShowDialog(this);
            if (editor.Expired is { } expired) throw expired;
        }
        finally
        {
            _editor = null;
        }
        if (_connected) await LoadRowsAsync(ct);
        else _notice.Text = _recovery.DocumentId is { } pending ? $"Cần tra cứu kết quả ghi sổ hóa đơn #{pending}."
            : "Mất kết nối. Tìm lại khi đã kết nối.";
    });

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_busy || !_connected || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang xử lý…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await action(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException exception) { if (!IsDisposed) await _expire(exception); }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!IsDisposed) _notice.Text = PurchaseUi.Failure(exception);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) UpdateActions();
        }
    }

    private void UpdateActions()
    {
        var ready = _connected && !_busy;
        _find.Enabled = ready;
        _add.Enabled = ready && _recovery.DocumentId is null && !_recovery.NewDraftUnconfirmed;
        _open.Enabled = ready && _grid.CurrentRow?.Tag is long;
        _recover.Visible = _recovery.DocumentId is not null;
        _recover.Enabled = ready;
        _previous.Enabled = ready && _page > 1;
        _next.Enabled = ready && _page * (long)PageSize < _total;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
