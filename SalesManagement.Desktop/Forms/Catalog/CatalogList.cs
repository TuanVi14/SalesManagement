using System.Globalization;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Catalog;

internal sealed record CatalogColumn(string Heading, string? Sort, float Weight = 100);
internal sealed record CatalogRow(long Id, bool IsActive, byte[] RowVersion, object?[] Cells);
internal sealed record CatalogChoice<T>(T Value, string Caption);

internal interface ICatalogPage
{
    void RestoreConnection();
}

internal sealed class CatalogList<T> : UserControl, ICatalogPage where T : class
{
    private const int PageSize = 50;
    private readonly SessionManager _session;
    private readonly string _route;
    private readonly Func<T, CatalogRow> _row;
    private readonly Func<T?, CancellationToken, Task<CatalogEditor>> _editor;
    private readonly Func<SessionExpiredException, Task> _expireSession;
    private readonly string? _groupRoute;
    private readonly CatalogColumn[] _columns;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TextBox _search = new() { Name = "CatalogSearch", Width = 210, MaxLength = 250, AccessibleName = "Từ khóa tìm kiếm" };
    private readonly TextBox _type = new() { Width = 120, MaxLength = 100, AccessibleName = "Lọc loại hàng", PlaceholderText = "Loại hàng" };
    private readonly ComboBox _groups = Filter("Nhóm");
    private readonly ComboBox _roles = Filter("Vai trò đối tác");
    private readonly ComboBox _states = Filter("Trạng thái");
    private readonly ComboBox _sorting = Filter("Sắp xếp");
    private readonly Button _find = Action("&Tìm");
    private readonly Button _refresh = Action("&Làm mới");
    private readonly Button _add = Action("&Thêm");
    private readonly Button _edit = Action("&Sửa");
    private readonly Button _view = Action("&Xem chi tiết");
    private readonly Button _status = Action("&Ngừng sử dụng");
    private readonly Button _previous = Action("Trang &trước");
    private readonly Button _next = Action("Trang &sau");
    private readonly Label _notice = new() { Name = "CatalogNotice", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly DataGridView _grid = new()
    {
        Name = "CatalogGrid", AccessibleName = "Danh sách danh mục", Dock = DockStyle.Fill,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ReadOnly = true,
        MultiSelect = false, RowHeadersVisible = false, AutoGenerateColumns = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
    private int _page = 1;
    private long _total;
    private bool _busy;
    private bool _loaded;
    private bool _retryRead;
    private bool _groupsLoaded;
    private bool _descending;
    private string _sort = "code";
    private string _query = "";
    private string _typeQuery = "";

    internal CatalogList(SessionManager session, string route, CatalogColumn[] columns, Func<T, CatalogRow> row,
        Func<T?, CancellationToken, Task<CatalogEditor>> editor, bool canWrite,
        Func<SessionExpiredException, Task> expireSession, string? groupRoute = null, bool partnerRoles = false)
    {
        _session = session;
        _route = route;
        _row = row;
        _editor = editor;
        _expireSession = expireSession;
        _groupRoute = groupRoute;
        _columns = columns;
        Name = "Catalog_" + route;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Padding = new Padding(8);
        _search.PlaceholderText = route switch
        {
            "products" => "Mã, tên hoặc barcode",
            "partners" => "Mã, tên, điện thoại hoặc khu vực",
            _ => "Mã hoặc tên"
        };
        var toolbar = Bar();
        toolbar.Controls.Add(_search);
        if (route == "products") toolbar.Controls.Add(_type);
        toolbar.Controls.Add(_find);
        if (groupRoute is not null)
        {
            BindChoices(_groups, new CatalogChoice<long?>[] { new(null, "Tất cả nhóm") });
            toolbar.Controls.Add(_groups);
        }

        if (partnerRoles)
        {
            BindChoices(_roles, new CatalogChoice<string?>[]
            {
                new(null, "Mọi vai trò"), new("customer", "Khách hàng"),
                new("supplier", "Nhà cung cấp"), new("both", "Cả hai vai trò")
            });
            toolbar.Controls.Add(_roles);
        }

        BindChoices(_states, new CatalogChoice<bool?>[]
        {
            new(null, "Mọi trạng thái"), new(true, "Đang sử dụng"), new(false, "Ngừng sử dụng")
        });
        BindChoices(_sorting, new CatalogChoice<(string Sort, bool Descending)>[]
        {
            new(("code", false), "Mã tăng dần"), new(("code", true), "Mã giảm dần"),
            new(("name", false), "Tên tăng dần"), new(("name", true), "Tên giảm dần")
        });
        toolbar.Controls.AddRange([_states, _sorting, _refresh, _add, _edit, _view, _status]);
        _add.Visible = _edit.Visible = _status.Visible = canWrite;
        _view.Visible = !canWrite;

        foreach (var column in columns)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = column.Heading, FillWeight = column.Weight, MinimumWidth = 50,
                SortMode = column.Sort is null ? DataGridViewColumnSortMode.NotSortable : DataGridViewColumnSortMode.Programmatic
            });
        }

        var footer = Bar();
        footer.Controls.AddRange([_previous, _next, _notice]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(toolbar, 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);

        VisibleChanged += async (_, _) =>
        {
            if (Visible && !_loaded) await ReloadAsync();
        };
        _find.Click += async (_, _) => await SearchAsync();
        async void SearchOnEnter(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await SearchAsync();
        }
        _search.KeyDown += SearchOnEnter;
        _type.KeyDown += SearchOnEnter;
        _refresh.Click += async (_, _) => { _groupsLoaded = false; await SearchAsync(); };
        _groups.SelectionChangeCommitted += async (_, _) => await SearchAsync();
        _states.SelectionChangeCommitted += async (_, _) => await SearchAsync();
        _roles.SelectionChangeCommitted += async (_, _) => await SearchAsync();
        _sorting.SelectionChangeCommitted += async (_, _) =>
        {
            if (_sorting.SelectedItem is not CatalogChoice<(string Sort, bool Descending)> choice) return;
            (_sort, _descending) = choice.Value;
            _page = 1;
            await ReloadAsync();
        };
        _previous.Click += async (_, _) => { _page--; await ReloadAsync(); };
        _next.Click += async (_, _) => { _page++; await ReloadAsync(); };
        _grid.SelectionChanged += (_, _) => UpdateActions();
        _grid.ColumnHeaderMouseClick += async (_, e) =>
        {
            if (_busy || columns[e.ColumnIndex].Sort is not { } sort) return;
            _descending = sort == _sort && !_descending;
            _sort = sort;
            _sorting.SelectedItem = _sorting.Items.Cast<CatalogChoice<(string, bool)>>()
                .First(choice => choice.Value == (_sort, _descending));
            _page = 1;
            await ReloadAsync();
        };
        _grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0 && _view.Enabled && Selected is { } value)
                await EditAsync(value, viewOnly: !canWrite);
        };
        _add.Click += async (_, _) => await EditAsync(null);
        _edit.Click += async (_, _) => { if (Selected is { } value) await EditAsync(value); };
        _view.Click += async (_, _) => { if (Selected is { } value) await EditAsync(value, viewOnly: true); };
        _status.Click += async (_, _) => await ChangeStatusAsync();
        UpdateActions();
    }

    private T? Selected => _grid.CurrentRow?.Tag as T;

    internal static void BindChoices<TChoice>(ComboBox combo, IEnumerable<CatalogChoice<TChoice>> choices)
    {
        combo.DisplayMember = nameof(CatalogChoice<TChoice>.Caption);
        combo.DataSource = choices.ToArray();
    }

    internal static async Task<List<CatalogItem>> ReadLookupAsync(SessionManager session, string route,
        CancellationToken cancellationToken)
    {
        var result = new List<CatalogItem>();
        for (var page = 1; ; page++)
        {
            var data = await session.SendCatalogAsync<PagedResult<CatalogItem>>(HttpMethod.Get,
                FormattableString.Invariant($"{route}?page={page}&pageSize=200&sort=name"), null, cancellationToken)
                ?? throw new InvalidDataException("Missing catalog lookup page.");
            result.AddRange(data.Items);
            if (result.Count >= data.TotalCount || data.Items.Count == 0) return result;
        }
    }

    public async void RestoreConnection()
    {
        if (Visible && _retryRead) await ReloadAsync();
    }

    private Task SearchAsync()
    {
        if (_busy) return Task.CompletedTask;
        _query = _search.Text.Trim();
        _typeQuery = _type.Text.Trim();
        _page = 1;
        return ReloadAsync();
    }

    private Task ReloadAsync() => RunAsync(LoadAsync, isRead: true);

    private async Task LoadAsync(CancellationToken ct)
    {
        if (!_groupsLoaded && _groupRoute is not null)
        {
            var selected = (_groups.SelectedItem as CatalogChoice<long?>)?.Value;
            var groups = await ReadLookupAsync(_session, _groupRoute, ct);
            ct.ThrowIfCancellationRequested();
            BindChoices(_groups, groups.Select(group => new CatalogChoice<long?>(group.Id, group.Name))
                .Prepend(new(null, "Tất cả nhóm")));
            if (selected is not null)
            {
                _groups.SelectedItem = _groups.Items.Cast<CatalogChoice<long?>>().FirstOrDefault(x => x.Value == selected)
                    ?? _groups.Items[0];
            }

            _groupsLoaded = true;
        }

        var path = FormattableString.Invariant($"{_route}?page={_page}&pageSize={PageSize}&sort={_sort}&descending={_descending}")
            + "&search=" + Uri.EscapeDataString(_query);
        if (_typeQuery.Length > 0) path += "&type=" + Uri.EscapeDataString(_typeQuery);
        if ((_groups.SelectedItem as CatalogChoice<long?>)?.Value is { } groupId)
            path += "&groupId=" + groupId.ToString(CultureInfo.InvariantCulture);
        if ((_roles.SelectedItem as CatalogChoice<string?>)?.Value is { } role)
            path += "&partnerRole=" + role;
        if ((_states.SelectedItem as CatalogChoice<bool?>)?.Value is { } active)
            path += "&isActive=" + active.ToString(CultureInfo.InvariantCulture);

        var data = await _session.SendCatalogAsync<PagedResult<T>>(HttpMethod.Get, path, null, ct)
            ?? throw new InvalidDataException("Missing catalog page.");
        ct.ThrowIfCancellationRequested();
        _total = data.TotalCount;
        var pages = Math.Max(1, (_total + PageSize - 1) / PageSize);
        if (_page > pages)
        {
            _page = (int)pages;
            await LoadAsync(ct);
            return;
        }

        _grid.Rows.Clear();
        foreach (var value in data.Items)
        {
            var cells = _row(value).Cells;
            var row = _grid.Rows[_grid.Rows.Add()];
            row.Tag = value;
            for (var index = 0; index < cells.Length; index++) row.Cells[index].Value = cells[index];
        }

        for (var index = 0; index < _columns.Length; index++)
        {
            if (_columns[index].Sort is null) continue;
            _grid.Columns[index].HeaderCell.SortGlyphDirection = _columns[index].Sort == _sort
                ? (_descending ? SortOrder.Descending : SortOrder.Ascending)
                : SortOrder.None;
        }

        _loaded = true;
        _retryRead = false;
        _notice.Text = _total == 0 ? "Không tìm thấy dữ liệu." : $"Trang {_page}/{pages} · {_total:N0} mục";
    }

    private Task EditAsync(T? value, bool viewOnly = false) => RunAsync(async ct =>
    {
        var selected = value is null ? null : _row(value);
        if (selected is not null)
        {
            value = await _session.SendCatalogAsync<T>(HttpMethod.Get, $"{_route}/{selected.Id}", null, ct)
                ?? throw new InvalidDataException("Missing catalog record.");
        }

        using var dialog = await _editor(value, ct);
        ct.ThrowIfCancellationRequested();
        if (viewOnly) dialog.SetReadOnly();
        else dialog.SaveAsync = async (data, token) =>
        {
            await _session.SendCatalogAsync<T>(selected is null ? HttpMethod.Post : HttpMethod.Patch,
                selected is null ? _route : $"{_route}/{selected.Id}", data, token);
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _groupsLoaded = false;
            await LoadAsync(ct);
        }
        else if (dialog.Expired is { } expired)
        {
            await _expireSession(expired);
        }
        else if (dialog.RefreshRequested)
        {
            await LoadAsync(ct);
        }
        else
        {
            _notice.Text = "Đã đóng cửa sổ chỉnh sửa.";
        }
    });

    private Task ChangeStatusAsync() => RunAsync(async ct =>
    {
        if (Selected is not { } value) return;
        var row = _row(value);
        var action = row.IsActive ? "ngừng sử dụng" : "kích hoạt lại";
        if (MessageBox.Show(this, $"Xác nhận {action} mục đã chọn?", "Đổi trạng thái",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
        {
            await _session.SendCatalogAsync<T>(HttpMethod.Patch, $"{_route}/{row.Id}/status",
                new CatalogStatusRequest(!row.IsActive, row.RowVersion), ct);
            await LoadAsync(ct);
        }
        else
        {
            _notice.Text = "Đã hủy đổi trạng thái.";
        }
    });

    private async Task RunAsync(Func<CancellationToken, Task> action, bool isRead = false)
    {
        if (_busy || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang xử lý…";
        UpdateActions();
        var ct = _lifetime.Token;
        try
        {
            await action(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (SessionExpiredException exception)
        {
            if (!IsDisposed) await _expireSession(exception);
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!IsDisposed)
            {
                _retryRead = isRead && exception is (OperationCanceledException
                    or HttpRequestException { StatusCode: null or >= System.Net.HttpStatusCode.InternalServerError });
                _loaded &= !isRead;
                _notice.Text = exception is CatalogProblemException problem ? problem.DisplayMessage : ApiFailure.GetMessage(exception);
            }
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) UpdateActions();
        }
    }

    private void UpdateActions()
    {
        _search.Enabled = _type.Enabled = _find.Enabled = _refresh.Enabled = !_busy;
        _states.Enabled = _groups.Enabled = _roles.Enabled = _sorting.Enabled = !_busy;
        _add.Enabled = !_busy;
        _previous.Enabled = !_busy && _loaded && _page > 1;
        _next.Enabled = !_busy && _loaded && _page * (long)PageSize < _total;
        var selected = Selected;
        _view.Enabled = _edit.Enabled = _status.Enabled = !_busy && _loaded && selected is not null;
        _status.Text = selected is not null && !_row(selected).IsActive ? "&Kích hoạt lại" : "&Ngừng sử dụng";
    }

    private static FlowLayoutPanel Bar() => new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
    private static ComboBox Filter(string name) => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = name, Width = 145
    };
    private static Button Action(string caption) => new() { Text = caption, AutoSize = true };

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
