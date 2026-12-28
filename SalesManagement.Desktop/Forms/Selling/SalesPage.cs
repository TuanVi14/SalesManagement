using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Selling;
using SalesManagement.Desktop.Forms.Import;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Selling;

internal sealed class SalesPage : UserControl, IBatchConnection
{
    private const int PageSize = 50;
    private readonly SessionManager _session;
    private readonly SalePostRecovery _recovery;
    private readonly Func<SessionExpiredException, Task> _expire;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TextBox _search = new()
    {
        Name = "SaleSearch", AccessibleName = "Tìm hóa đơn bán",
        PlaceholderText = "Số hóa đơn, mã hoặc tên khách", Width = 225, MaxLength = 250
    };
    private readonly ComboBox _status = new()
    {
        Name = "SaleStatus", AccessibleName = "Trạng thái", Width = 115, DropDownStyle = ComboBoxStyle.DropDownList
    };
    private readonly DateTimePicker _from = FilterDate("SaleFrom", "Từ ngày");
    private readonly DateTimePicker _to = FilterDate("SaleTo", "Đến ngày");
    private readonly Button _find = PurchaseUi.Button("SaleFind", "&Tìm");
    private readonly Button _refresh = PurchaseUi.Button("SaleRefresh", "Làm &mới");
    private readonly Button _add = PurchaseUi.Button("SaleAdd", "&Lập hóa đơn");
    private readonly Button _open = PurchaseUi.Button("SaleOpen", "&Mở hóa đơn");
    private readonly Button _recover = PurchaseUi.Button("SaleRecover", "Tra cứu ghi &sổ");
    private readonly Button _reconcileDraft = PurchaseUi.Button("SaleReconcileDraft", "Đã đối chiếu nháp");
    private readonly Button _previous = PurchaseUi.Button("SalePrevious", "Trang t&rước");
    private readonly Button _next = PurchaseUi.Button("SaleNext", "Trang sa&u");
    private readonly Label _notice = new() { Name = "SaleNotice", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly DataGridView _grid = new()
    {
        Name = "SaleList", AccessibleName = "Danh sách hóa đơn bán", Dock = DockStyle.Fill, ReadOnly = true,
        RowHeadersVisible = false, BackgroundColor = Color.White, MultiSelect = false, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private SaleEditor? _editor;
    private int _page = 1;
    private long _total;
    private string _filter = "";
    private bool _connected;
    private bool _busy;
    private bool _loaded;

    internal SalesPage(SessionManager session, SalePostRecovery recovery, Func<SessionExpiredException, Task> expire)
    {
        _session = session;
        _recovery = recovery;
        _expire = expire;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Name = "SalesPage";
        _status.Items.AddRange(["Mọi trạng thái", "Nháp", "Đã ghi sổ"]);
        _status.SelectedIndex = 0;
        foreach (var heading in new[] { "Số / ID", "Ngày bán", "Khách hàng", "Trạng thái", "Tổng tiền (đ)", "Đã thu (đ)", "Phải thu (đ)" })
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = heading, SortMode = DataGridViewColumnSortMode.NotSortable, MinimumWidth = 75
            });
        }
        for (var column = 4; column < _grid.Columns.Count; column++)
            _grid.Columns[column].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        filters.Controls.AddRange([_search, _status, PurchaseUi.Label("Từ"), _from, PurchaseUi.Label("Đến"), _to, _find]);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        actions.Controls.AddRange([_add, _open, _refresh, _recover, _reconcileDraft]);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        footer.Controls.AddRange([_previous, _next, _notice]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(filters, 0, 0);
        layout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(_grid, 0, 2);
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);
        footer.SizeChanged += (_, _) => _notice.MaximumSize = new Size(Math.Max(1, footer.ClientSize.Width - 8), 0);

        _find.Click += async (_, _) => await FindAsync();
        _refresh.Click += async (_, _) => await ReloadAsync();
        _search.KeyDown += async (_, e) =>
        {
            if (e.KeyData != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await FindAsync();
        };
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await OpenSelectedAsync(); };
        _grid.KeyDown += async (_, e) =>
        {
            if (e.KeyData != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await OpenSelectedAsync();
        };
        _grid.SelectionChanged += (_, _) => UpdateActions();
        _add.Click += async (_, _) => await OpenAsync(null);
        _open.Click += async (_, _) => await OpenSelectedAsync();
        _recover.Click += async (_, _) =>
        {
            if (_recovery.DocumentId is { } id) await OpenAsync(id);
        };
        _reconcileDraft.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, "Xác nhận đã đối chiếu kết quả lập nháp trên máy chủ và có thể lập hóa đơn tiếp theo?",
                "Đối chiếu nháp", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            _recovery.NewDraftUnconfirmed = false;
            await ReloadAsync();
        };
        _previous.Click += async (_, _) => await RunAsync(ct => LoadRowsAsync(_page - 1, _filter, ct));
        _next.Click += async (_, _) => await RunAsync(ct => LoadRowsAsync(_page + 1, _filter, ct));
        UpdateActions();
    }

    public async void UpdateConnection(bool connected)
    {
        _connected = connected;
        _editor?.UpdateConnection(connected);
        if (!connected && !_busy) _notice.Text = "Mất kết nối máy chủ.";
        UpdateActions();
        if (connected && !_loaded && Visible) await ReloadAsync();
    }

    private static DateTimePicker FilterDate(string name, string caption) => new()
    {
        Name = name, AccessibleName = caption, ShowCheckBox = true, Checked = false,
        Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Width = 115
    };

    private Task FindAsync()
    {
        if (_from.Checked && _to.Checked && _from.Value.Date > _to.Value.Date)
        {
            _notice.Text = "Ngày kết thúc phải từ ngày bắt đầu trở đi.";
            return Task.CompletedTask;
        }
        var filter = "&search=" + Uri.EscapeDataString(_search.Text.Trim());
        if (_status.SelectedIndex > 0) filter += $"&status={_status.SelectedIndex - 1}";
        if (_from.Checked) filter += FormattableString.Invariant($"&fromDate={_from.Value:yyyy-MM-dd}");
        if (_to.Checked) filter += FormattableString.Invariant($"&toDate={_to.Value:yyyy-MM-dd}");
        return RunAsync(ct => LoadRowsAsync(1, filter, ct));
    }

    private Task ReloadAsync() => RunAsync(ct => LoadRowsAsync(_page, _filter, ct));

    private async Task LoadRowsAsync(int page, string filter, CancellationToken ct)
    {
        var data = await ReadPageAsync(page, filter, ct);
        var lastPage = Math.Max(1, (data.TotalCount + PageSize - 1) / PageSize);
        if (page > lastPage)
        {
            page = (int)lastPage;
            data = await ReadPageAsync(page, filter, ct);
        }
        ct.ThrowIfCancellationRequested();
        _page = page;
        _filter = filter;
        _total = data.TotalCount;
        _grid.Rows.Clear();
        foreach (var row in data.Items)
        {
            _grid.Rows[_grid.Rows.Add(row.Number ?? $"Nháp #{row.Id}", row.BusinessDate.ToString("dd/MM/yyyy"),
                row.PartnerName ?? "Khách lẻ", PurchaseUi.Status(row.Status), PurchaseUi.Amount(row.Total),
                PurchaseUi.Amount(row.PaidAmount), PurchaseUi.Amount(row.OutstandingAmount))].Tag = row.Id;
        }
        _loaded = true;
        _notice.Text = _recovery.DocumentId is { } pending ? $"Cần tra cứu kết quả ghi sổ hóa đơn #{pending}."
            : _recovery.NewDraftUnconfirmed ? "Chưa rõ kết quả lập nháp. Đối chiếu danh sách trước khi lập hóa đơn tiếp theo."
            : _total == 0 ? "Không tìm thấy hóa đơn." : $"Trang {_page} · {_total:N0} hóa đơn";
    }

    private Task<PagedResult<SaleDocumentResponse>> ReadPageAsync(int page, string filter, CancellationToken ct) =>
        PurchaseUi.RequestAsync<PagedResult<SaleDocumentResponse>>(_session, HttpMethod.Get,
            $"documents?docType=sale&page={page}&pageSize={PageSize}{filter}", null, ct);

    private Task OpenSelectedAsync() => _grid.CurrentRow?.Tag is long id ? OpenAsync(id) : Task.CompletedTask;

    private Task OpenAsync(long? id) => RunAsync(async ct =>
    {
        if (id is null && (_recovery.DocumentId is not null || _recovery.NewDraftUnconfirmed)) return;
        var document = id is null ? null : await PurchaseUi.RequestAsync<SaleDocumentResponse>(_session,
            HttpMethod.Get, $"documents/{id}", null, ct);
        ct.ThrowIfCancellationRequested();
        using var editor = new SaleEditor(_session, _recovery, document, ct);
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
        if (_connected) await LoadRowsAsync(_page, _filter, ct);
        else _notice.Text = "Mất kết nối. Tìm lại hoặc tra cứu khi đã kết nối.";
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
            if (!IsDisposed)
                _notice.Text = exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                    ? "Không tìm thấy hóa đơn bán." : ApiFailure.GetMessage(exception);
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
        _find.Enabled = _refresh.Enabled = ready;
        _add.Enabled = ready && _recovery.DocumentId is null && !_recovery.NewDraftUnconfirmed;
        _open.Enabled = ready && _grid.CurrentRow?.Tag is long;
        _recover.Visible = _recovery.DocumentId is not null;
        _recover.Enabled = ready;
        _reconcileDraft.Visible = _recovery.NewDraftUnconfirmed;
        _reconcileDraft.Enabled = ready && _loaded;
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
