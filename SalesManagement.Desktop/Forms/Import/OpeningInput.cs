using System.Globalization;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Opening;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Import;

internal sealed class OpeningInput : UserControl
{
    private readonly record struct Option(long Id, string Text);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Name = "OpeningKinds" };
    private readonly DateTimePicker _date = new() { Name = "OpeningDate", AccessibleName = "Ngày đầu kỳ", Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Width = 115 };
    private readonly TextBox _note = new() { Name = "OpeningNote", AccessibleName = "Ghi chú lô", MaxLength = 1000, Width = 355, PlaceholderText = "Ghi chú của lô đầu kỳ" };
    private readonly Dictionary<OpeningKind, DataGridView> _grids = [];
    private readonly Dictionary<OpeningKind, Dictionary<string, string>> _labels = [];
    private Dictionary<long, ProductResponse> _products = [];
    private readonly Dictionary<string, Dictionary<long, string>> _captions = [];
    private Option[] _units = [];

    internal OpeningInput()
    {
        Dock = DockStyle.Fill;
        _date.Value = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date;
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        top.Controls.AddRange([new Label { Text = "Ngày đầu kỳ", AutoSize = true, Anchor = AnchorStyles.Left }, _date, _note]);
        AddGrid(OpeningKind.Stock, ("product", "Hàng hóa", true), ("warehouse", "Kho", true),
            ("unit", "Đơn vị", true), ("quantity", "Số lượng", false), ("value", "Giá trị tồn (đ)", false), ("source", "Nguồn", false));
        AddGrid(OpeningKind.Receivable, ("partner", "Khách hàng", true), ("value", "Phải thu (đ)", false),
            ("dueDate", "Hạn thanh toán", false), ("source", "Nguồn", false));
        AddGrid(OpeningKind.Payable, ("partner", "Nhà cung cấp", true), ("value", "Phải trả (đ)", false),
            ("dueDate", "Hạn thanh toán", false), ("source", "Nguồn", false));
        AddGrid(OpeningKind.Cash, ("cash", "Tài khoản quỹ", true), ("value", "Số dư (đ)", false), ("source", "Nguồn", false));
        var help = new Label
        {
            Text = "Số lượng dùng dấu phẩy thập phân. Giá trị nhập bằng đồng nguyên. Hạn thanh toán dùng ngày/tháng/năm.",
            AutoSize = true, Dock = DockStyle.Bottom, Padding = new Padding(2, 5, 5, 2)
        };
        Controls.Add(_tabs);
        Controls.Add(help);
        Controls.Add(top);
        _date.ValueChanged += (_, _) => InputChanged?.Invoke();
        _note.TextChanged += (_, _) => InputChanged?.Invoke();
        var stock = _grids[OpeningKind.Stock];
        stock.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (stock.IsCurrentCellDirty && stock.CurrentCell is DataGridViewComboBoxCell)
                stock.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        stock.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != stock.Columns["product"]!.Index) return;
            var row = stock.Rows[e.RowIndex];
            var choices = row.Cells["product"].Value is long id && _products.TryGetValue(id, out var product)
                ? _units.Where(unit => unit.Id == product.BaseUnitId ||
                    product.Units.Any(item => item.UnitId == unit.Id && item.IsActive)).ToArray()
                : [];
            var unit = (DataGridViewComboBoxCell)row.Cells["unit"];
            unit.Value = null;
            unit.DataSource = choices;
            if (choices.Length == 1) unit.Value = choices[0].Id;
        };
    }

    internal bool Loaded { get; private set; }
    internal DateOnly BusinessDate => DateOnly.FromDateTime(_date.Value);
    internal string? Note => Optional(_note.Text);
    internal event Action? InputChanged;

    internal async Task LoadAsync(SessionManager session, CancellationToken ct)
    {
        var products = await ListAsync<ProductResponse>(session, "products", ct);
        var units = await ListAsync<CatalogItem>(session, "units", ct);
        var warehouses = await ListAsync<CatalogItem>(session, "warehouses", ct);
        var partners = await ListAsync<PartnerResponse>(session, "partners", ct);
        var cash = await ListAsync<CatalogItem>(session, "cash-accounts", ct);
        ct.ThrowIfCancellationRequested();
        _products = products.ToDictionary(item => item.Id);
        _units = Options(units);
        var productOptions = products.Select(item => new Option(item.Id, $"{item.Code} · {item.Name}")).ToArray();
        var warehouseOptions = Options(warehouses);
        var cashOptions = Options(cash);
        Bind(OpeningKind.Stock, "product", productOptions);
        Bind(OpeningKind.Stock, "warehouse", warehouseOptions);
        Bind(OpeningKind.Receivable, "partner", partners.Where(item => item.IsCustomer)
            .Select(item => new Option(item.Id, $"{item.Code} · {item.FullName}")));
        Bind(OpeningKind.Payable, "partner", partners.Where(item => item.IsSupplier)
            .Select(item => new Option(item.Id, $"{item.Code} · {item.FullName}")));
        Bind(OpeningKind.Cash, "cash", cashOptions);
        _captions["Hàng"] = Names(productOptions);
        _captions["Kho"] = Names(warehouseOptions);
        _captions["ĐVT"] = Names(_units);
        _captions["Quỹ"] = Names(cashOptions);
        _captions["Đối tác"] = partners.ToDictionary(item => item.Id, item => $"{item.Code} · {item.FullName}");
        Loaded = true;
    }

    internal string NameOf(string group, long id) => _captions.TryGetValue(group, out var items) &&
        items.TryGetValue(id, out var name) ? name : $"{group} #{id}";

    internal OpeningPreviewRequest? Read(out string? message)
    {
        var lines = new List<OpeningLineRequest>();
        foreach (var (kind, grid) in _grids)
        {
            grid.EndEdit();
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow || row.Cells.Cast<DataGridViewCell>().All(cell => cell.Value is null or "")) continue;
                row.ErrorText = "";
                var line = ReadRow(kind, row, out var field, out var error);
                if (line is not null)
                {
                    lines.Add(line);
                    if (lines.Count > 1000)
                    {
                        message = "Mỗi lô đầu kỳ có tối đa 1.000 dòng.";
                        return null;
                    }
                    continue;
                }
                _tabs.SelectedIndex = (int)kind - 1;
                grid.CurrentCell = row.Cells[field!];
                row.ErrorText = error!;
                message = $"{KindName(kind)}, dòng {row.Index + 1}, {_labels[kind][field!]}: {error}";
                return null;
            }
        }
        message = lines.Count == 0 ? "Nhập ít nhất một dòng đầu kỳ." : null;
        if (message is not null) return null;
        return new OpeningPreviewRequest(BusinessDate, Note, lines);
    }

    internal static string KindName(OpeningKind kind) => kind switch
    {
        OpeningKind.Stock => "Tồn kho",
        OpeningKind.Receivable => "Phải thu",
        OpeningKind.Payable => "Phải trả",
        OpeningKind.Cash => "Quỹ",
        _ => "Đầu kỳ"
    };

    private static OpeningLineRequest? ReadRow(OpeningKind kind, DataGridViewRow row, out string? field, out string? message)
    {
        field = "value";
        message = "Nhập số tiền không âm bằng đồng nguyên.";
        if (!decimal.TryParse(Text("value"), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value > 9_999_999_999_999_999_999m)
            return null;

        var source = Optional(Text("source"));
        if (kind == OpeningKind.Stock)
        {
            foreach (var name in new[] { "product", "warehouse", "unit" })
            {
                if (Id(name) is not null) continue;
                field = name;
                message = "Chọn một giá trị từ danh mục.";
                return null;
            }
            field = "quantity";
            message = "Nhập số lượng không âm, tối đa 13 chữ số nguyên và 6 chữ số thập phân.";
            var quantity = Text("quantity").Trim();
            var separator = quantity.IndexOf(',');
            if (!decimal.TryParse(quantity, NumberStyles.AllowDecimalPoint, Vietnamese, out var count) || count < 0
                || count > 9_999_999_999_999.999999m || (separator >= 0 && quantity.Length - separator - 1 > 6))
                return null;
            return new OpeningLineRequest(kind, Id("product"), Id("warehouse"), Id("unit"), count, ValueVnd: value, SourceRef: source);
        }

        if (kind == OpeningKind.Cash)
        {
            field = "cash";
            message = "Chọn tài khoản quỹ.";
            return Id("cash") is { } account ? new OpeningLineRequest(kind, CashAccountId: account, ValueVnd: value, SourceRef: source) : null;
        }

        field = "partner";
        message = "Chọn đối tác.";
        if (Id("partner") is not { } partner) return null;
        var dueDate = Optional(Text("dueDate"));
        DateOnly? due = null;
        if (dueDate is not null)
        {
            field = "dueDate";
            message = "Nhập ngày theo định dạng dd/MM/yyyy.";
            if (!DateOnly.TryParseExact(dueDate, ["dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
                return null;
            due = date;
        }
        return new OpeningLineRequest(kind, PartnerId: partner, ValueVnd: value, DueDate: due, SourceRef: source);

        long? Id(string name) => row.Cells[name].Value as long?;
        string Text(string name) => row.Cells[name].Value as string ?? "";
    }

    private void AddGrid(OpeningKind kind, params (string Key, string Caption, bool Combo)[] columns)
    {
        var grid = new DataGridView
        {
            Name = "OpeningGrid_" + kind, AccessibleName = KindName(kind), Dock = DockStyle.Fill,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToResizeRows = false,
            BackgroundColor = Color.White, MultiSelect = false
        };
        foreach (var (key, caption, combo) in columns)
        {
            DataGridViewColumn column = combo
                ? new DataGridViewComboBoxColumn { DisplayMember = nameof(Option.Text), ValueMember = nameof(Option.Id) }
                : new DataGridViewTextBoxColumn { MaxInputLength = key == "source" ? 100 : 24 };
            column.Name = key;
            column.HeaderText = caption;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns.Add(column);
        }
        var tab = new TabPage(KindName(kind));
        grid.CellValueChanged += (_, _) => InputChanged?.Invoke();
        grid.UserDeletedRow += (_, _) => InputChanged?.Invoke();
        tab.Controls.Add(grid);
        _tabs.TabPages.Add(tab);
        _grids.Add(kind, grid);
        _labels.Add(kind, columns.ToDictionary(column => column.Key, column => column.Caption));
    }

    private void Bind(OpeningKind kind, string field, IEnumerable<Option> options) =>
        ((DataGridViewComboBoxColumn)_grids[kind].Columns[field]!).DataSource = options.ToArray();

    private static Option[] Options(IEnumerable<CatalogItem> items) =>
        items.Select(item => new Option(item.Id, $"{item.Code} · {item.Name}")).ToArray();

    private static Dictionary<long, string> Names(IEnumerable<Option> options) =>
        options.ToDictionary(item => item.Id, item => item.Text);

    private static string? Optional(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static async Task<List<T>> ListAsync<T>(SessionManager session, string route, CancellationToken ct)
    {
        var results = new List<T>();
        for (var page = 1; ; page++)
        {
            var data = await session.SendCatalogAsync<PagedResult<T>>(HttpMethod.Get,
                FormattableString.Invariant($"{route}?page={page}&pageSize=200&sort=name&isActive=true"), null, ct)
                ?? throw new InvalidDataException("Missing opening lookup.");
            results.AddRange(data.Items);
            if (results.Count >= data.TotalCount || data.Items.Count == 0) return results;
        }
    }
}
