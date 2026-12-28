using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Returning;
using SalesManagement.Desktop.Forms.Import;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Returning;

internal sealed class ReturnPage : UserControl, IBatchConnection
{
    private const int PageSize = 50;
    private readonly SessionManager _session;
    private readonly string _kind;
    private readonly ReturnPostRecovery _recovery;
    private readonly bool _canRefund;
    private readonly bool _canReadCost;
    private readonly Func<SessionExpiredException, Task> _expire;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TextBox _search = new()
    {
        Name = "ReturnSearch", AccessibleName = "Tìm chứng từ trả hàng",
        PlaceholderText = "Số chứng từ hoặc tên đối tác", Width = 225, MaxLength = 250
    };
    private readonly ComboBox _status = new()
    {
        Name = "ReturnStatus", AccessibleName = "Trạng thái", Width = 125, DropDownStyle = ComboBoxStyle.DropDownList
    };
    private readonly DateTimePicker _from = ReturnUi.DateField("ReturnFrom", "Từ ngày", filter: true);
    private readonly DateTimePicker _to = ReturnUi.DateField("ReturnTo", "Đến ngày", filter: true);
    private readonly Button _find = PurchaseUi.Button("ReturnFind", "&Tìm");
    private readonly Button _refresh = PurchaseUi.Button("ReturnRefresh", "Làm &mới");
    private readonly Button _add = PurchaseUi.Button("ReturnAdd", "&Lập phiếu trả");
    private readonly Button _open = PurchaseUi.Button("ReturnOpen", "&Mở phiếu");
    private readonly Button _recover = PurchaseUi.Button("ReturnRecover", "Tra cứu ghi &sổ");
    private readonly Button _reconcile = PurchaseUi.Button("ReturnReconcile", "Đã đối chiếu nháp");
    private readonly Button _previous = PurchaseUi.Button("ReturnPrevious", "Trang &trước");
    private readonly Button _next = PurchaseUi.Button("ReturnNext", "Trang sa&u");
    private readonly Label _notice = new() { Name = "ReturnListNotice", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly DataGridView _grid = ReturnUi.Grid("ReturnList", "Danh sách chứng từ trả hàng");
    private ReturnEditor? _editor;
    private int _page = 1;
    private long _total;
    private string _filter = "";
    private bool _connected;
    private bool _busy;
    private bool _loaded;

    internal ReturnPage(SessionManager session, string kind, ReturnPostRecovery recovery, bool canRefund,
        bool canReadCost, Func<SessionExpiredException, Task> expire)
    {
        _session = session;
        _kind = kind;
        _recovery = recovery;
        _canRefund = canRefund;
        _canReadCost = canReadCost;
        _expire = expire;
        Name = "ReturnPage";
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _status.Items.AddRange(["Mọi trạng thái", "Nháp", "Đã ghi sổ", "Đã hủy", "Đã đảo"]);
        _status.SelectedIndex = 0;
        _grid.ReadOnly = true;
        ReturnUi.Column(_grid, "Number", "Số / ID", 135);
        ReturnUi.Column(_grid, "Date", "Ngày trả", 100);
        ReturnUi.Column(_grid, "Original", "ID hóa đơn gốc", 125);
        ReturnUi.Column(_grid, "Partner", "Đối tác", 220);
        ReturnUi.Column(_grid, "Status", "Trạng thái", 100);
        ReturnUi.Column(_grid, "Total", "Tổng tiền (đ)", 130, numeric: true);

        var footer = ReturnUi.Bar(_previous, _next, _notice);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(ReturnUi.Bar(_search, _status, PurchaseUi.Label("Từ"), _from, PurchaseUi.Label("Đến"), _to, _find), 0, 0);
        layout.Controls.Add(ReturnUi.Bar(_add, _open, _refresh, _recover, _reconcile), 0, 1);
        layout.Controls.Add(_grid, 0, 2);
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);
        footer.SizeChanged += (_, _) => _notice.MaximumSize = new Size(Math.Max(1, footer.ClientSize.Width - 12), 0);

        VisibleChanged += async (_, _) => { if (Visible && _connected && !_loaded) await ReloadAsync(); };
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
        _recover.Click += async (_, _) => { if (_recovery.Pending is { } pending) await OpenAsync(pending.DocumentId); };
        _reconcile.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, "Đã đối chiếu kết quả lập nháp trên máy chủ?",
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
        var last = Math.Max(1, (data.TotalCount + PageSize - 1) / PageSize);
        if (page > last)
        {
            page = (int)last;
            data = await ReadPageAsync(page, filter, ct);
        }
        ct.ThrowIfCancellationRequested();
        (_page, _filter, _total) = (page, filter, data.TotalCount);
        _grid.Rows.Clear();
        foreach (var row in data.Items)
            _grid.Rows[_grid.Rows.Add(row.Number ?? $"Nháp #{row.Id}", row.BusinessDate.ToString("dd/MM/yyyy"),
                row.OriginalDocumentId, row.PartnerName ?? "Khách lẻ", PurchaseUi.Status(row.Status),
                PurchaseUi.Amount(row.Total))].Tag = row.Id;
        _loaded = true;
        _notice.Text = _recovery.Pending is { } pending ? $"Cần tra cứu kết quả ghi sổ phiếu #{pending.DocumentId}."
            : _recovery.NewDraftUnconfirmed ? "Chưa rõ kết quả lập nháp. Đối chiếu danh sách trước khi lập phiếu tiếp."
            : _total == 0 ? "Không tìm thấy phiếu trả hàng." : $"Trang {_page} · {_total:N0} phiếu";
    }

    private Task<PagedResult<ReturnSummary>> ReadPageAsync(int page, string filter, CancellationToken ct) =>
        PurchaseUi.RequestAsync<PagedResult<ReturnSummary>>(_session, HttpMethod.Get,
            FormattableString.Invariant($"{ReturnUi.Route(_kind)}?page={page}&pageSize={PageSize}{filter}"), null, ct);

    private Task OpenSelectedAsync() => _grid.CurrentRow?.Tag is long id ? OpenAsync(id) : Task.CompletedTask;

    private Task OpenAsync(long? id) => RunAsync(async ct =>
    {
        if (id is null && _recovery.HasUnconfirmed) return;
        var document = id is null ? null : await PurchaseUi.RequestAsync<ReturnDocumentResponse>(_session,
            HttpMethod.Get, $"{ReturnUi.Route(_kind)}/{id}", null, ct);
        ct.ThrowIfCancellationRequested();
        if (document is not null)
        {
            if (document.Id != id) throw new InvalidDataException("Unexpected return document.");
            _recovery.ObserveLookup(document);
        }
        using var editor = new ReturnEditor(_session, _kind, _recovery, _canRefund, _canReadCost, document, ct);
        _editor = editor;
        try
        {
            editor.UpdateConnection(_connected);
            editor.ShowDialog(this);
            if (editor.Expired is { } expired) throw expired;
        }
        finally { _editor = null; }
        if (_connected) await LoadRowsAsync(_page, _filter, ct);
        else _notice.Text = "Mất kết nối. Tìm lại hoặc tra cứu khi đã kết nối.";
    });

    private async Task RunAsync(Func<CancellationToken, Task> operation)
    {
        if (_busy || !_connected || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang tải…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await operation(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException failure) { if (!IsDisposed) await _expire(failure); }
        catch (Exception failure) when (ApiFailure.IsExpected(failure))
        {
            if (!IsDisposed) _notice.Text = ReturnUi.Failure(failure);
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
        _add.Enabled = ready && !_recovery.HasUnconfirmed;
        _open.Enabled = ready && _grid.CurrentRow?.Tag is long;
        _recover.Visible = _recovery.Pending is not null;
        _recover.Enabled = ready;
        _reconcile.Visible = _recovery.NewDraftUnconfirmed;
        _reconcile.Enabled = ready && _loaded;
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
