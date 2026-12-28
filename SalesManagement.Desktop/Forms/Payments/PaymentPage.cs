using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Import;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Forms.Returning;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed class PaymentPage : UserControl, IBatchConnection
{
    private const int PageSize = 50;
    private readonly SessionManager _session;
    private readonly IReadOnlyList<short> _purposes;
    private readonly PaymentRecovery _recovery;
    private readonly bool _canReadCash;
    private readonly Func<SessionExpiredException, Task> _expire;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TextBox _search = new()
    {
        Name = "PaymentSearch", AccessibleName = "Tìm phiếu thu chi", PlaceholderText = "Số phiếu hoặc diễn giải",
        Width = 190, MaxLength = 250
    };
    private readonly ComboBox _status = PaymentUi.Choice("PaymentStatus", "Trạng thái", 120);
    private readonly ComboBox _purpose = PaymentUi.Choice("PaymentPurposeFilter", "Loại phiếu", 160);
    private readonly NumericUpDown _partner = PaymentUi.IdFilter("PaymentPartnerFilter", "ID đối tác");
    private readonly NumericUpDown _account = PaymentUi.IdFilter("PaymentAccountFilter", "ID quỹ");
    private readonly DateTimePicker _from = ReturnUi.DateField("PaymentFrom", "Từ ngày", filter: true);
    private readonly DateTimePicker _to = ReturnUi.DateField("PaymentTo", "Đến ngày", filter: true);
    private readonly Button _find = PurchaseUi.Button("PaymentFind", "&Tìm");
    private readonly Button _refresh = PurchaseUi.Button("PaymentRefresh", "Làm &mới");
    private readonly Button _add = PurchaseUi.Button("PaymentAdd", "&Lập phiếu");
    private readonly Button _open = PurchaseUi.Button("PaymentOpen", "&Mở phiếu");
    private readonly Button _recover = PurchaseUi.Button("PaymentRecover", "Tra cứu ghi &sổ");
    private readonly Button _reconcile = PurchaseUi.Button("PaymentReconcile", "Đã đối chiếu nháp");
    private readonly Button _previous = PurchaseUi.Button("PaymentPrevious", "Trang &trước");
    private readonly Button _next = PurchaseUi.Button("PaymentNext", "Trang sa&u");
    private readonly Label _notice = new() { Name = "PaymentListNotice", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly DataGridView _grid = ReturnUi.Grid("PaymentList", "Danh sách phiếu thu chi");
    private PaymentEditor? _editor;
    private int _page = 1;
    private long _total;
    private string _filter = "";
    private bool _connected;
    private bool _busy;
    private bool _loaded;
    private bool _disposed;

    internal PaymentPage(SessionManager session, IReadOnlyList<short> purposes, PaymentRecovery recovery,
        bool canReadCash, Func<SessionExpiredException, Task> expire)
    {
        _session = session;
        _purposes = purposes;
        _recovery = recovery;
        _canReadCash = canReadCash;
        _expire = expire;
        Name = "PaymentPage";
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _status.Items.AddRange(["Mọi trạng thái", "Nháp", "Đã ghi sổ", "Đã hủy", "Đã đảo"]);
        _status.SelectedIndex = 0;
        _purpose.DisplayMember = nameof(PurchaseChoice.Caption);
        _purpose.Items.AddRange(purposes.Select(purpose => new PurchaseChoice(purpose, PaymentUi.PurposeCaption(purpose)))
            .Prepend(new(0, "Mọi loại phiếu")).ToArray());
        _purpose.SelectedIndex = 0;
        _grid.ReadOnly = true;
        ReturnUi.Column(_grid, "Number", "Số phiếu / ID", 125);
        ReturnUi.Column(_grid, "Purpose", "Loại phiếu", 160);
        ReturnUi.Column(_grid, "Date", "Ngày phiếu", 98);
        ReturnUi.Column(_grid, "Partner", "ID đối tác", 80);
        ReturnUi.Column(_grid, "Account", "ID quỹ", 68);
        ReturnUi.Column(_grid, "Amount", "Số tiền (đ)", 120, numeric: true);
        ReturnUi.Column(_grid, "Status", "Trạng thái", 103);
        ReturnUi.Column(_grid, "Note", "Diễn giải", 220);

        var footer = ReturnUi.Bar(_previous, _next, _notice);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(ReturnUi.Bar(_search, _purpose, _status, PurchaseUi.Label("Từ"), _from,
            PurchaseUi.Label("Đến"), _to, PurchaseUi.Label("ID đối tác"), _partner,
            PurchaseUi.Label("ID quỹ"), _account, _find), 0, 0);
        var filterHint = PurchaseUi.Label("Để ID bằng 0 để xem tất cả.");
        layout.Controls.Add(ReturnUi.Bar(_add, _open, _refresh, _recover, _reconcile, filterHint), 0, 1);
        layout.Controls.Add(_grid, 0, 2);
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);
        footer.SizeChanged += (_, _) => _notice.MaximumSize = new Size(Math.Max(1, footer.ClientSize.Width - 12), 0);

        VisibleChanged += async (_, _) => { if (Visible && !_loaded) await ReloadAsync(); };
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
        _recover.Click += async (_, _) => { if (recovery.Pending is { } pending) await OpenAsync(pending.Id); };
        _reconcile.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, "Bạn đã đối chiếu nháp có thể đã được tạo trên máy chủ?", "Đối chiếu nháp",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            recovery.NewDraftUnconfirmed = false;
            await ReloadAsync();
        };
        _previous.Click += async (_, _) => await RunAsync(ct => LoadRowsAsync(_page - 1, _filter, ct));
        _next.Click += async (_, _) => await RunAsync(ct => LoadRowsAsync(_page + 1, _filter, ct));
        UpdateActions();
    }

    public async void UpdateConnection(bool connected)
    {
        if (_disposed) return;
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
        if (_purpose.SelectedItem is PurchaseChoice { Id: > 0 } purpose) filter += FormattableString.Invariant($"&purpose={purpose.Id}");
        if (_status.SelectedIndex > 0) filter += FormattableString.Invariant($"&status={_status.SelectedIndex - 1}");
        if (_partner.Value > 0) filter += FormattableString.Invariant($"&partnerId={_partner.Value}");
        if (_account.Value > 0) filter += FormattableString.Invariant($"&cashAccountId={_account.Value}");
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
        foreach (var item in data.Items)
        {
            var row = _grid.Rows[_grid.Rows.Add(item.Number ?? $"Nháp #{item.Id}", PaymentUi.PurposeCaption(item.Purpose),
                item.BusinessDate.ToString("dd/MM/yyyy"), item.PartnerId?.ToString() ?? "", item.CashAccountId,
                PurchaseUi.Amount(item.Amount), PurchaseUi.Status(item.Status), item.Note ?? "")];
            row.Tag = item.Id;
            row.Cells["Note"].ToolTipText = item.Note ?? "";
        }
        _loaded = true;
        _notice.Text = _recovery.Pending is { } pending ? $"Cần tra cứu kết quả ghi sổ phiếu #{pending.Id}."
            : _recovery.NewDraftUnconfirmed ? "Chưa rõ kết quả lập nháp. Đối chiếu danh sách trước khi lập phiếu tiếp."
            : _total == 0 ? "Không tìm thấy phiếu thu chi." : $"Trang {_page} · {_total:N0} phiếu";
    }

    private Task<PagedResult<PaymentSummary>> ReadPageAsync(int page, string filter, CancellationToken ct) =>
        PurchaseUi.RequestAsync<PagedResult<PaymentSummary>>(_session, HttpMethod.Get,
            FormattableString.Invariant($"payments?page={page}&pageSize={PageSize}{filter}"), null, ct);

    private Task OpenSelectedAsync() => _grid.CurrentRow?.Tag is long id ? OpenAsync(id) : Task.CompletedTask;

    private Task OpenAsync(long? id) => RunAsync(async ct =>
    {
        if (id is null && _recovery.HasUnconfirmed) return;
        var document = id is null ? null : await PurchaseUi.RequestAsync<PaymentResponse>(_session, HttpMethod.Get,
            FormattableString.Invariant($"payments/{id}"), null, ct);
        ct.ThrowIfCancellationRequested();
        if (document is not null && (document.Id != id || !_purposes.Contains(document.Purpose)))
            throw new InvalidDataException("Unexpected payment response.");
        using var editor = new PaymentEditor(_session, _purposes, _recovery, _canReadCash, document, ct);
        _editor = editor;
        try
        {
            editor.UpdateConnection(_connected);
            editor.ShowDialog(this);
            if (editor.Expired is { } expired) throw expired;
        }
        finally { _editor = null; }
        if (_connected) await LoadRowsAsync(_page, _filter, ct);
        else _notice.Text = "Mất kết nối. Tra cứu lại khi đã kết nối.";
    });

    private async Task RunAsync(Func<CancellationToken, Task> operation)
    {
        if (_busy || !_connected || _disposed) return;
        _busy = true;
        _notice.Text = "Đang tải…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await operation(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException failure) { if (!_disposed) await _expire(failure); }
        catch (Exception failure) when (ApiFailure.IsExpected(failure))
        {
            if (!_disposed) _notice.Text = PaymentUi.Failure(failure);
        }
        finally
        {
            _busy = false;
            if (!_disposed) UpdateActions();
        }
    }

    private void UpdateActions()
    {
        var ready = _connected && !_busy && !_disposed;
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
        if (disposing && !_disposed)
        {
            _disposed = true;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
