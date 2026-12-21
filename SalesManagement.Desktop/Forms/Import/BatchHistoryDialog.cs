using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Forms.Import;

internal sealed record HistoryRow(long Id, string Type, string Source, string Status);
internal sealed record HistoryPage(IReadOnlyList<HistoryRow> Rows, long Total);

internal sealed class BatchHistoryDialog : Form
{
    private const int PageSize = 50;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AccessibleName = "Lịch sử lô", ReadOnly = true, RowHeadersVisible = false,
        BackgroundColor = Color.White, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly Button _view = new() { Text = "&Mở lô", AutoSize = true };
    private readonly Button _previous = new() { Text = "Trang &trước", AutoSize = true };
    private readonly Button _next = new() { Text = "Trang &sau", AutoSize = true };
    private readonly Label _notice = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Func<int, int, CancellationToken, Task<HistoryPage>> _load;
    private readonly CancellationTokenSource _lifetime;
    private int _page = 1;
    private long _total;
    private bool _busy;

    internal BatchHistoryDialog(Func<int, int, CancellationToken, Task<HistoryPage>> load, CancellationToken ct)
    {
        _load = load;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Text = "Lịch sử lô";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(710, 420);
        MinimumSize = new Size(520, 260);
        ShowInTaskbar = false;
        var close = new Button { Text = "&Đóng", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        actions.Controls.AddRange([_previous, _next, _view, close, _notice]);
        foreach (var heading in new[] { "ID lô", "Loại / Ngày", "Nguồn / Số lô", "Trạng thái" })
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = heading, SortMode = DataGridViewColumnSortMode.NotSortable });
        Controls.Add(_grid);
        Controls.Add(actions);
        CancelButton = close;
        AcceptButton = _view;
        Shown += async (_, _) => await LoadAsync();
        _previous.Click += async (_, _) => { _page--; await LoadAsync(); };
        _next.Click += async (_, _) => { _page++; await LoadAsync(); };
        _view.Click += (_, _) => OpenSelected();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenSelected(); };
        _grid.SelectionChanged += (_, _) => UpdateActions();
        FormClosing += (_, _) => _lifetime.Cancel();
        UpdateActions();
    }

    internal long BatchId { get; private set; }
    internal SessionExpiredException? Expired { get; private set; }

    private void OpenSelected()
    {
        if (_busy || _grid.CurrentRow?.Tag is not long id) return;
        BatchId = id;
        DialogResult = DialogResult.OK;
    }

    private async Task LoadAsync()
    {
        _busy = true;
        _notice.Text = "Đang tải…";
        UpdateActions();
        var ct = _lifetime.Token;
        try
        {
            var data = await _load(_page, PageSize, ct);
            ct.ThrowIfCancellationRequested();
            _total = data.Total;
            _grid.Rows.Clear();
            foreach (var row in data.Rows)
                _grid.Rows[_grid.Rows.Add(row.Id, row.Type, row.Source, row.Status)].Tag = row.Id;
            _notice.Text = _total == 0 ? "Chưa có lô." : $"Trang {_page} · {_total:N0} lô";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (SessionExpiredException exception)
        {
            if (IsDisposed) return;
            Expired = exception;
            DialogResult = DialogResult.Abort;
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!IsDisposed) _notice.Text = ApiFailure.GetMessage(exception);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) UpdateActions();
        }
    }

    private void UpdateActions()
    {
        _previous.Enabled = !_busy && _page > 1;
        _next.Enabled = !_busy && _page * (long)PageSize < _total;
        _view.Enabled = !_busy && _grid.CurrentRow?.Tag is long;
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
