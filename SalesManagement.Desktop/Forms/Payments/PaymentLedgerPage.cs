using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Import;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Forms.Returning;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed partial class PaymentLedgerPage : UserControl, IBatchConnection
{
    private const int PageSize = 50;
    private readonly SessionManager _session;
    private readonly short? _debtDirection;
    private readonly IReadOnlySet<string> _permissions;
    private readonly Func<SessionExpiredException, Task> _expire;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DateTimePicker _from = ReturnUi.DateField("LedgerFrom", "Từ ngày");
    private readonly DateTimePicker _to = ReturnUi.DateField("LedgerTo", "Đến ngày");
    private readonly NumericUpDown _partner = PaymentUi.IdFilter("LedgerPartnerId", "ID đối tác");
    private readonly NumericUpDown _account = PaymentUi.IdFilter("LedgerAccountId", "ID tài khoản quỹ");
    private readonly NumericUpDown _debtItem = PaymentUi.IdFilter("LedgerDebtItemId", "ID khoản nợ");
    private readonly ComboBox _purpose = PaymentUi.Choice("LedgerPurpose", "Mục đích thu chi", 160);
    private readonly ComboBox _method = PaymentUi.Choice("LedgerMethod", "Phương thức quỹ", 128);
    private readonly ComboBox _view = PaymentUi.Choice("LedgerView", "Chế độ xem công nợ", 160);
    private readonly TextBox _search = new()
    {
        Name = "LedgerSearch", AccessibleName = "Tìm theo diễn giải", PlaceholderText = "Tìm theo diễn giải",
        Width = 180, MaxLength = 250
    };
    private readonly Button _find = PurchaseUi.Button("LedgerFind", "&Xem sổ");
    private readonly Button _previous = PurchaseUi.Button("LedgerPrevious", "Trang &trước");
    private readonly Button _next = PurchaseUi.Button("LedgerNext", "Trang &sau");
    private readonly Button _source = PurchaseUi.Button("LedgerSource", "&Tra cứu nguồn");
    private readonly Label _totals = LedgerLabel("LedgerTotals");
    private readonly Label _scope = LedgerLabel("LedgerScope");
    private readonly Label _reference = LedgerLabel("LedgerReference");
    private readonly Label _notice = LedgerLabel("LedgerNotice");
    private readonly DataGridView _grid = ReturnUi.Grid("LedgerGrid", "Dòng sổ");
    private LedgerFilter? _loadedFilter;
    private int _page = 1;
    private long _total;
    private bool _busy;
    private bool _connected;
    private bool _disposed;

    internal PaymentLedgerPage(SessionManager session, short? debtDirection, IReadOnlySet<string> permissions,
        Func<SessionExpiredException, Task> expire)
    {
        _session = session;
        _debtDirection = debtDirection;
        _permissions = permissions;
        _expire = expire;

        Name = "PaymentLedgerPage";
        AccessibleName = debtDirection switch { 1 => "Sổ phải thu", 2 => "Sổ phải trả", _ => "Sổ quỹ" };
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        var today = PaymentUi.Today;
        _from.Value = new DateTime(today.Year, today.Month, 1);
        _to.Value = today.ToDateTime(TimeOnly.MinValue);
        _grid.ReadOnly = true;
        _grid.ShowCellToolTips = true;
        _purpose.Items.Add("Mọi mục đích");
        for (short purpose = 1; purpose <= 8; purpose++) _purpose.Items.Add(PaymentUi.PurposeCaption(purpose));
        _purpose.SelectedIndex = 0;
        _method.Items.AddRange(["Mọi phương thức", "Tiền mặt", "Chuyển khoản"]);
        _method.SelectedIndex = 0;
        _view.Items.AddRange(["Chi tiết phát sinh", "Tổng hợp đối tác"]);
        _view.SelectedIndex = 0;

        var dates = ReturnUi.Bar(PurchaseUi.Label("Từ"), _from, PurchaseUi.Label("Đến"), _to,
            PurchaseUi.Label("ID đối tác"), _partner);
        var filters = debtDirection is null
            ? ReturnUi.Bar(PurchaseUi.Label("ID quỹ"), _account, _method, _purpose, _search, _find)
            : ReturnUi.Bar(_view, PurchaseUi.Label("ID khoản nợ"), _debtItem, _find);
        var footer = ReturnUi.Bar(_previous, _next, _source, _notice);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 7; row++)
            layout.RowStyles.Add(row == 4 ? new(SizeType.Percent, 100) : new(SizeType.AutoSize));
        layout.Controls.Add(dates, 0, 0);
        layout.Controls.Add(filters, 0, 1);
        layout.Controls.Add(_scope, 0, 2);
        layout.Controls.Add(_totals, 0, 3);
        layout.Controls.Add(_grid, 0, 4);
        layout.Controls.Add(footer, 0, 5);
        layout.Controls.Add(_reference, 0, 6);
        Controls.Add(layout);
        layout.SizeChanged += (_, _) =>
        {
            var width = Math.Max(1, layout.ClientSize.Width - 24);
            foreach (var caption in new[] { _scope, _totals, _notice, _reference })
                caption.MaximumSize = new Size(width, 0);
        };

        VisibleChanged += async (_, _) => { if (Visible && _loadedFilter is null) await FindAsync(); };
        _view.SelectedIndexChanged += (_, _) => UpdateActions();
        _find.Click += async (_, _) => await FindAsync();
        _previous.Click += async (_, _) => await MovePageAsync(_page - 1);
        _next.Click += async (_, _) => await MovePageAsync(_page + 1);
        _source.Click += async (_, _) => await OpenSelectionAsync();
        _grid.SelectionChanged += (_, _) => { _reference.Text = ""; UpdateActions(); };
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await OpenSelectionAsync(); };
        _grid.KeyDown += async (_, e) =>
        {
            if (e.KeyData != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await OpenSelectionAsync();
        };
        _search.KeyDown += async (_, e) =>
        {
            if (e.KeyData != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await FindAsync();
        };
        UpdateActions();
    }

    public async void UpdateConnection(bool connected)
    {
        if (_disposed) return;
        _connected = connected;
        if (!connected && !_busy) _notice.Text = "Mất kết nối máy chủ.";
        UpdateActions();
        if (connected && Visible && _loadedFilter is null) await FindAsync();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.F2 || !_partner.Enabled) return base.ProcessCmdKey(ref msg, keyData);
        _partner.Focus();
        return true;
    }

    private static Label LedgerLabel(string name) => new() { Name = name, AutoSize = true, Margin = new Padding(6, 3, 6, 3) };

    private Task FindAsync()
    {
        if (_busy || !_connected || _disposed) return Task.CompletedTask;
        var from = DateOnly.FromDateTime(_from.Value);
        var to = DateOnly.FromDateTime(_to.Value);
        if (to < from)
        {
            _notice.Text = "Ngày kết thúc phải từ ngày bắt đầu trở đi.";
            return Task.CompletedTask;
        }

        var filter = new LedgerFilter(from, to, (long)_partner.Value,
            (long)_account.Value, _method.SelectedIndex, _purpose.SelectedIndex, _search.Text.Trim(),
            (long)_debtItem.Value, _debtDirection is not null && _view.SelectedIndex == 1);
        return RunAsync(ct => LoadAsync(filter, 1, ct));
    }

    private Task MovePageAsync(int page) => _loadedFilter is { } filter
        ? RunAsync(ct => LoadAsync(filter, page, ct)) : Task.CompletedTask;

    private async Task LoadAsync(LedgerFilter filter, int page, CancellationToken ct)
    {
        if (_debtDirection is null)
        {
            var response = await ReadAsync<PeriodLedger<CashLedgerLine>>(filter, page, ct);
            if (response.Movements.TotalCount > 0 && response.Movements.Items.Count == 0 && page > 1)
            {
                await LoadAsync(filter, LastPage(response.Movements.TotalCount, page), ct);
                return;
            }
            RenderCash(response.Movements.Items);
            ShowLoaded(filter, page, response.Movements.TotalCount, response.Totals);
            return;
        }

        if (filter.Summary)
        {
            var response = await ReadAsync<PagedResult<DebtSummaryLine>>(filter, page, ct);
            if (response.TotalCount > 0 && response.Items.Count == 0 && page > 1)
            {
                await LoadAsync(filter, LastPage(response.TotalCount, page), ct);
                return;
            }
            RenderSummary(response.Items);
            ShowLoaded(filter, page, response.TotalCount, null);
            return;
        }

        var debt = await ReadAsync<PeriodLedger<DebtLedgerLine>>(filter, page, ct);
        if (debt.Movements.TotalCount > 0 && debt.Movements.Items.Count == 0 && page > 1)
        {
            await LoadAsync(filter, LastPage(debt.Movements.TotalCount, page), ct);
            return;
        }
        RenderDebt(debt.Movements.Items);
        ShowLoaded(filter, page, debt.Movements.TotalCount, debt.Totals);
    }

    private Task<T> ReadAsync<T>(LedgerFilter filter, int page, CancellationToken ct) where T : class
    {
        string route = _debtDirection is null ? "reports/cash-ledger"
            : filter.Summary ? "reports/debt-summary" : "reports/debt-ledger";
        var query = FormattableString.Invariant($"fromDate={filter.From:yyyy-MM-dd}&toDate={filter.To:yyyy-MM-dd}&page={page}&pageSize={PageSize}");
        if (filter.Partner > 0) query += FormattableString.Invariant($"&partnerId={filter.Partner}");
        if (_debtDirection is { } direction)
        {
            query += FormattableString.Invariant($"&direction={direction}");
            if (!filter.Summary && filter.DebtItem > 0) query += FormattableString.Invariant($"&debtItemId={filter.DebtItem}");
        }
        else
        {
            if (filter.Account > 0) query += FormattableString.Invariant($"&cashAccountId={filter.Account}");
            if (filter.Method > 0) query += FormattableString.Invariant($"&method={filter.Method}");
            if (filter.Purpose > 0) query += FormattableString.Invariant($"&purpose={filter.Purpose}");
            if (filter.Search.Length > 0) query += "&search=" + Uri.EscapeDataString(filter.Search);
        }
        return PurchaseUi.RequestAsync<T>(_session, HttpMethod.Get, $"{route}?{query}", null, ct);
    }

    private static int LastPage(long total, int requested) => (int)Math.Min(requested - 1, (total - 1) / PageSize + 1);

    private void ShowLoaded(LedgerFilter filter, int page, long total, LedgerTotals? totals)
    {
        (_loadedFilter, _page, _total) = (filter, page, total);
        var scope = _debtDirection switch
        {
            1 => "Phải thu (AR)",
            2 => "Phải trả (AP)",
            _ when filter.Partner > 0 || filter.Purpose > 0 || filter.Search.Length > 0 => "Tổng theo phạm vi lọc",
            _ when filter.Account > 0 => $"Số dư quỹ #{filter.Account}",
            _ when filter.Method > 0 => $"Tổng số dư theo phương thức {_method.Items[filter.Method]}",
            _ => "Tổng số dư các quỹ"
        };
        _scope.Text = $"{scope} · {filter.From:dd/MM/yyyy} – {filter.To:dd/MM/yyyy}";
        _totals.Text = totals is null ? "Số dư theo từng đối tác hiển thị trong bảng."
            : $"Dư đầu kỳ: {PaymentUi.Money(totals.Opening)}   Tăng: {PaymentUi.Money(totals.Increase)}   "
                + $"Giảm: {PaymentUi.Money(totals.Decrease)}   Dư cuối kỳ: {PaymentUi.Money(totals.Closing)}";
        _notice.Text = total == 0 ? "Không có dữ liệu phù hợp." : $"Trang {page} · {total:N0} dòng";
    }

    private Task OpenSelectionAsync()
    {
        if (!_source.Enabled) return Task.CompletedTask;
        if (_grid.CurrentRow?.Tag is DebtSummaryLine partner)
        {
            _partner.Value = partner.PartnerId;
            _debtItem.Value = 0;
            _view.SelectedIndex = 0;
            return FindAsync();
        }
        if (_grid.CurrentRow?.Tag is not LedgerSource reference) return Task.CompletedTask;
        return RunAsync(ct => ReadSourceAsync(reference, ct), showLoading: false);
    }

    private async Task RunAsync(Func<CancellationToken, Task> operation, bool showLoading = true)
    {
        if (_busy || !_connected || _disposed) return;
        _busy = true;
        if (showLoading) _notice.Text = "Đang tải sổ…";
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
        _find.Enabled = ready;
        _previous.Enabled = ready && _page > 1;
        _next.Enabled = ready && _page * (long)PageSize < _total;
        _source.Enabled = ready && _grid.CurrentRow?.Tag is LedgerSource or DebtSummaryLine;
        _source.Text = _grid.CurrentRow?.Tag is DebtSummaryLine ? "&Xem phát sinh" : "&Tra cứu nguồn";
        _debtItem.Enabled = _view.SelectedIndex == 0;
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

    private sealed record LedgerFilter(DateOnly From, DateOnly To, long Partner, long Account, int Method,
        int Purpose, string Search, long DebtItem, bool Summary);
}
