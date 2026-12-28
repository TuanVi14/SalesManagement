using System.Net;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Selling;
using SalesManagement.Desktop.Forms.Catalog;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Selling;

internal sealed partial class SaleEditor : Form
{
    private const string Route = "documents";
    private const decimal MaxVnd = 9_999_999_999_999_999_999m;
    private readonly SessionManager _session;
    private readonly SalePostRecovery _recovery;
    private readonly CancellationTokenSource _lifetime;
    private CancellationTokenRegistration _closeOnCancellation;
    private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 200 };
    private readonly Dictionary<long, ProductResponse> _products = [];
    private readonly Dictionary<long, PartnerResponse> _partners = [];
    private readonly Dictionary<(long Warehouse, long Product), StockAvailabilityResponse> _stock = [];
    private PurchaseChoice[] _warehouses = [], _accounts = [];
    private readonly Label _heading = new() { Name = "SaleHeading", AutoSize = true, Font = new Font("Segoe UI", 15, FontStyle.Bold) };
    private readonly Label _summary = new() { Name = "SaleTotals", AutoSize = true };
    private readonly Label _notice = new() { Name = "SaleEditorNotice", AutoSize = true, ForeColor = Color.SaddleBrown };
    private readonly Label _stockNotice = new() { Name = "SaleStockNotice", AutoSize = true, ForeColor = Color.SaddleBrown };
    private readonly TextBox _customerSearch = Entry("SalePartnerSearch", "Mã, tên hoặc số điện thoại", 205, 250);
    private readonly ComboBox _customer = Choice("SaleCustomer", "Khách hàng", 210);
    private readonly TextBox _address = Entry("SaleAddress", "Địa chỉ khách hàng", 275, 500);
    private readonly ComboBox _warehouse = Choice("SaleWarehouse", "Kho mặc định cho dòng mới", 170);
    private readonly DateTimePicker _date = DateField("SaleDate", "Ngày bán");
    private readonly DateTimePicker _due = DateField("SaleDueDate", "Hạn nợ");
    private readonly TextBox _product = Entry("SaleProductSearch", "Mã, tên hoặc barcode", 185, 250);
    private readonly ComboBox _matches = Choice("SaleProductMatches", "Kết quả tìm hàng", 220);
    private readonly SaleLines _lines = new();
    private readonly ComboBox _discountType = Choice("SaleDiscountType", "Kiểu chiết khấu", 122);
    private readonly TextBox _discount = Entry("SaleDiscount", "Chiết khấu", 85, 22);
    private readonly TextBox _paid = Entry("SalePaid", "Tiền thanh toán", 115, 22);
    private readonly ComboBox _cash = Choice("SaleCash", "Quỹ nhận tiền", 150);
    private readonly TextBox _note = Entry("SaleNote", "Ghi chú hóa đơn", 215, 1000);
    private readonly Button _findCustomer = PurchaseUi.Button("SalePartnerFind", "Tìm &khách");
    private readonly Button _find = PurchaseUi.Button("SaleProductFind", "Tìm &hàng");
    private readonly Button _add = PurchaseUi.Button("SaleAddLine", "&Thêm dòng");
    private readonly Button _remove = PurchaseUi.Button("SaleRemoveLine", "Bỏ &dòng");
    private readonly Button _stockRefresh = PurchaseUi.Button("SaleStockRefresh", "Cập nhật tồn/nợ");
    private readonly Button _save = PurchaseUi.Button("SaleSave", "&Lưu nháp");
    private readonly Button _post = PurchaseUi.Button("SalePost", "&Ghi sổ");
    private readonly Button _reload = PurchaseUi.Button("SaleReload", "Tra &cứu hóa đơn");
    private readonly Button _retry = PurchaseUi.Button("SaleRetry", "Thử lại ghi sổ");
    private readonly Button _lookup = PurchaseUi.Button("SaleLoadLookups", "Tải danh mục");
    private readonly Button _close = PurchaseUi.Button("SaleClose", "Đón&g");
    private SaleDocumentResponse? _document;
    private SaleCustomerDebtResponse? _debt;
    private string _lastSearch = "";
    private bool _connected;
    private bool _busy;
    private bool _readingPreview;
    private bool _loaded;
    private bool _dirty;
    private bool _applying;
    private bool _draftUnconfirmed;
    private bool _mustReload;
    private int _previewRevision;

    internal SaleEditor(SessionManager session, SalePostRecovery recovery, SaleDocumentResponse? document,
        CancellationToken cancellationToken)
    {
        _session = session;
        _recovery = recovery;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Name = "SaleEditor";
        Text = "Hóa đơn bán hàng";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(1110, 690);
        MinimumSize = new Size(670, 500);
        ShowInTaskbar = false;
        KeyPreview = true;
        _errors.ContainerControl = this;
        _address.ReadOnly = true;
        _address.TabStop = false;
        _date.Value = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date;
        _due.ShowCheckBox = true;
        _due.Checked = false;
        _discountType.Items.AddRange(["Không chiết khấu", "Số tiền (đ)", "Tỷ lệ (%)"]);
        _discountType.SelectedIndex = 0;
        _discount.Text = _paid.Text = "0";
        _close.DialogResult = DialogResult.Cancel;
        CancelButton = _close;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 8, ColumnCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < layout.RowCount; row++)
            layout.RowStyles.Add(row == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(_heading, 0, 0);
        layout.Controls.Add(Bar(PurchaseUi.Label("Ngày"), _date, PurchaseUi.Label("Hạn nợ"), _due,
            PurchaseUi.Label("Kho"), _warehouse, _note), 0, 1);
        layout.Controls.Add(Bar(_customerSearch, _findCustomer, _customer, _address), 0, 2);
        layout.Controls.Add(Bar(_product, _find, _matches, _add, _remove, _stockRefresh), 0, 3);
        layout.Controls.Add(_lines, 0, 4);
        layout.Controls.Add(Bar(PurchaseUi.Label("Chiết khấu"), _discountType, _discount,
            PurchaseUi.Label("Thu (đ)"), _paid, PurchaseUi.Label("Quỹ"), _cash), 0, 5);
        layout.Controls.Add(Bar(_summary, _stockNotice, _notice), 0, 6);
        layout.Controls.Add(Bar(_lookup, _reload, _save, _post, _retry, _close), 0, 7);
        Controls.Add(layout);
        Resize += (_, _) => FitLabels();
        FitLabels();

        foreach (var text in new[] { _discount, _paid, _note }) text.TextChanged += (_, _) => MarkEdited();
        _customer.SelectedIndexChanged += (_, _) =>
        {
            if (_applying) return;
            _address.Text = Selected(_customer) is { } id && _partners.TryGetValue(id, out var partner) ? partner.Address ?? "" : "";
            _debt = null;
            MarkEdited();
            SchedulePreview();
        };
        _cash.SelectedIndexChanged += (_, _) => MarkEdited();
        _discountType.SelectedIndexChanged += (_, _) => MarkEdited();
        _date.ValueChanged += (_, _) => MarkEdited();
        _due.ValueChanged += (_, _) => MarkEdited();
        _lines.LinesChanged += () => { MarkEdited(); ShowStock(); SchedulePreview(); };
        _lines.SelectionChanged += (_, _) => UpdateActions();
        _customerSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (_findCustomer.Enabled) await SearchCustomersAsync();
        };
        _product.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (_add.Enabled && _lastSearch == _product.Text.Trim()) AddLine();
            else if (_find.Enabled) await SearchProductsAsync(addExact: true);
        };
        _matches.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || !_add.Enabled) return;
            e.SuppressKeyPress = true;
            AddLine();
        };
        _product.TextChanged += (_, _) =>
        {
            if (_product.Text.Trim() != _lastSearch) _matches.DataSource = null;
        };
        _matches.SelectedIndexChanged += (_, _) => UpdateActions();
        _findCustomer.Click += async (_, _) => await SearchCustomersAsync();
        _find.Click += async (_, _) => await SearchProductsAsync(addExact: false);
        _add.Click += (_, _) => AddLine();
        _remove.Click += (_, _) => { if (_remove.Enabled) _lines.RemoveCurrent(); };
        _stockRefresh.Click += async (_, _) => await RefreshPreviewAsync(force: true);
        _previewTimer.Tick += async (_, _) =>
        {
            _previewTimer.Stop();
            await RefreshPreviewAsync(force: false);
        };
        _lookup.Click += async (_, _) => await LoadLookupsAsync();
        _reload.Click += async (_, _) => await ReloadAsync();
        _save.Click += async (_, _) => await SaveAsync();
        _post.Click += async (_, _) => await PostAsync();
        _retry.Click += async (_, _) => await RetryAsync();
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.F2 && _product.CanFocus) { _product.Focus(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.F3 && _customerSearch.CanFocus) { _customerSearch.Focus(); e.SuppressKeyPress = true; }
            if (e.Control && e.KeyCode == Keys.S && _save.Enabled)
            {
                e.SuppressKeyPress = true;
                await SaveAsync();
            }
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (_post.Enabled && !_lines.IsCurrentCellInEditMode && ActiveControl is not TextBoxBase)
                    await PostAsync();
            }
        };
        FormClosing += (_, e) =>
        {
            if (_lifetime.IsCancellationRequested || e.CloseReason != CloseReason.UserClosing) return;
            if (_busy) e.Cancel = true;
            else if (_dirty && !_draftUnconfirmed && !Confirm("Đóng và bỏ các thay đổi chưa lưu?", Text)) e.Cancel = true;
        };
        Shown += async (_, _) =>
        {
            _closeOnCancellation = _lifetime.Token.Register(() =>
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(() => { if (!IsDisposed) Close(); });
            });
            var work = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, work.Width - 24), Math.Min(Height, work.Height - 24));
            if (_connected && _document is not { Status: not 0 }) await LoadLookupsAsync();
        };
        ObserveLookup(document);
        ApplyDocument(document);
    }

    internal SessionExpiredException? Expired { get; private set; }

    internal void UpdateConnection(bool connected)
    {
        _connected = connected;
        if (!connected)
        {
            _previewRevision++;
            _stock.Clear();
            _debt = null;
            ShowStock();
            UpdateTotals();
            _notice.Text = "Mất kết nối máy chủ. Có thể tiếp tục nhập dữ liệu tại cửa sổ này.";
        }
        else SchedulePreview();
        UpdateActions();
    }

    private bool IsPending => _document is not null && _recovery.DocumentId == _document.Id;
    private bool CanEdit => _loaded && (_document?.Status ?? 0) == 0 && !_draftUnconfirmed && !IsPending;

    private void UpdateActions()
    {
        var editable = CanEdit && !_busy;
        var online = _connected && !_busy;
        _customerSearch.Enabled = _customer.Enabled = _warehouse.Enabled = _date.Enabled = _due.Enabled = _note.Enabled = editable;
        _discountType.Enabled = _paid.Enabled = _cash.Enabled = editable;
        _discount.Enabled = editable && _discountType.SelectedIndex > 0;
        _lines.ReadOnly = !editable;
        _product.Enabled = _matches.Enabled = editable;
        _find.Enabled = _findCustomer.Enabled = editable && online;
        _add.Enabled = editable && _matches.SelectedItem is not null && _lines.RowCount < 500;
        _remove.Enabled = editable && _lines.CurrentRow is not null;
        _save.Enabled = editable && online && !_mustReload && (_document is null || _dirty);
        _post.Enabled = editable && online && !_mustReload && !_dirty && _document?.Status == 0 && _recovery.DocumentId is null;
        _reload.Enabled = online && _document is not null;
        _retry.Visible = IsPending;
        _retry.Enabled = online && IsPending && _recovery.Pending?.CheckedDraft == true;
        _lookup.Visible = !_loaded && _document is not { Status: not 0 };
        _lookup.Enabled = online && _lookup.Visible;
        _stockRefresh.Enabled = online && !_readingPreview && editable;
        _close.Enabled = !_busy;
    }

    private async Task LoadLookupsAsync()
    {
        await RunAsync(async ct =>
        {
            var warehouses = await PurchaseUi.LookupAsync<CatalogItem>(_session, "warehouses", ct);
            var units = await PurchaseUi.LookupAsync<CatalogItem>(_session, "units", ct);
            var accounts = await PurchaseUi.LookupAsync<CatalogItem>(_session, "cash-accounts", ct);
            _warehouses = warehouses.Select(item => new PurchaseChoice(item.Id, $"{item.Code} · {item.Name}")).ToArray();
            _accounts = accounts.Select(item => new PurchaseChoice(item.Id,
                $"{item.Name} · {(item.Method == 1 ? "Tiền mặt" : "Chuyển khoản")}")).Prepend(new(0, "Không thanh toán")).ToArray();
            _lines.LoadChoices(_warehouses, units.Select(item => new PurchaseChoice(item.Id, item.Name)).ToArray());
            await LoadDocumentProductsAsync(_document, ct);
            ct.ThrowIfCancellationRequested();
            _loaded = true;
            ApplyDocument(_document, warehouses.FirstOrDefault(item => item.IsDefault)?.Id);
            _notice.Text = IsPending ? "Hóa đơn vẫn là nháp. Có thể thử lại với mã giao dịch đã giữ."
                : "Nhập số bằng dấu phẩy thập phân. Chọn quỹ khi có thu tiền.";
        });
        SchedulePreview();
    }

    private async Task LoadDocumentProductsAsync(SaleDocumentResponse? document, CancellationToken ct)
    {
        if (document is not { Status: 0 }) return;
        foreach (var id in document.Lines.Select(line => line.ProductId).Distinct())
        {
            try { _products[id] = await RequestAsync<ProductResponse>(HttpMethod.Get, $"products/{id}", null, ct); }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound) { _products.Remove(id); }
        }
    }

    private async Task SearchCustomersAsync()
    {
        var search = _customerSearch.Text.Trim();
        if (search.Length == 0) { _notice.Text = "Nhập mã, tên hoặc số điện thoại để tìm khách hàng."; return; }
        await RunAsync(async ct =>
        {
            var result = await RequestAsync<PagedResult<PartnerResponse>>(HttpMethod.Get,
                "partners?partnerRole=customer&isActive=true&pageSize=50&sort=name&search=" + Uri.EscapeDataString(search), null, ct);
            ct.ThrowIfCancellationRequested();
            var current = Selected(_customer) ?? 0;
            var customers = result.Items.Where(item => item.IsCustomer && item.IsActive).ToArray();
            foreach (var customer in customers) _partners[customer.Id] = customer;
            var exact = customers.FirstOrDefault(item => item.Code.Equals(search, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Phone, search, StringComparison.OrdinalIgnoreCase));
            _applying = true;
            try
            {
                var fallback = _partners.TryGetValue(current, out var selected)
                    ? $"{selected.Code} · {selected.FullName}" : _document?.PartnerName;
                Bind(_customer, CustomerChoices(customers), exact?.Id ?? current, fallback);
            }
            finally { _applying = false; }
            if (exact is not null && current != exact.Id)
            {
                _address.Text = exact.Address ?? "";
                _debt = null;
                MarkEdited();
            }
            _notice.Text = customers.Length == 0 ? "Không tìm thấy khách hàng đang sử dụng."
                : result.TotalCount > customers.Length ? "Hiện 50 kết quả. Thu hẹp từ khóa để tìm khách khác."
                : $"Có {customers.Length} khách hàng phù hợp.";
        });
        if (_customer.Enabled) _customer.Focus();
        SchedulePreview();
    }

    private async Task SearchProductsAsync(bool addExact)
    {
        var search = _product.Text.Trim();
        if (search.Length == 0) { _notice.Text = "Nhập mã, tên hoặc barcode để tìm hàng."; return; }
        var exactFound = false;
        await RunAsync(async ct =>
        {
            var result = await RequestAsync<PagedResult<ProductResponse>>(HttpMethod.Get,
                "products?isActive=true&pageSize=50&sort=name&search=" + Uri.EscapeDataString(search), null, ct);
            ct.ThrowIfCancellationRequested();
            _lastSearch = search;
            foreach (var product in result.Items) _products[product.Id] = product;
            var choices = result.Items.Select(item => new PurchaseChoice(item.Id, $"{item.Code} · {item.Name}")).ToArray();
            var exact = result.Items.FirstOrDefault(item =>
                item.Units.Any(unit => unit.IsActive && string.Equals(unit.Barcode, search, StringComparison.OrdinalIgnoreCase)))
                ?? result.Items.FirstOrDefault(item => item.Code.Equals(search, StringComparison.OrdinalIgnoreCase));
            Bind(_matches, choices, exact?.Id ?? choices.FirstOrDefault()?.Id);
            exactFound = exact is not null;
            _notice.Text = choices.Length == 0 ? "Không tìm thấy hàng đang sử dụng."
                : result.TotalCount > choices.Length ? "Hiện 50 kết quả. Thu hẹp từ khóa để tìm hàng khác."
                : $"Có {choices.Length} kết quả.";
        });
        if (_add.Enabled && addExact && exactFound) AddLine();
        else if (_matches.Enabled && _matches.SelectedIndex >= 0) _matches.Focus();
    }

    private void AddLine()
    {
        if (!_add.Enabled || Selected(_matches) is not { } id || !_products.TryGetValue(id, out var product)) return;
        _lines.AddProduct(product, Selected(_warehouse), _lastSearch);
        _product.Clear();
        _notice.Text = "Đã thêm dòng. Nhập số lượng và đơn giá bán.";
    }

    private void ApplyDocument(SaleDocumentResponse? document, long? defaultWarehouse = null)
    {
        _applying = true;
        try
        {
            _document = document;
            _previewRevision++;
            _stock.Clear();
            _debt = null;
            _errors.Clear();
            Bind(_customer, CustomerChoices(_partners.Values), document?.PartnerId ?? 0, document?.PartnerName);
            Bind(_warehouse, _warehouses, document?.Lines.FirstOrDefault()?.WarehouseId ?? defaultWarehouse ?? Selected(_warehouse));
            Bind(_cash, _accounts.Length == 0 ? [new(0, "Không thanh toán")] : _accounts, document?.CashAccountId ?? 0);
            _address.Text = document?.PartnerAddress ?? "";
            if (document is not null)
            {
                _date.Value = document.BusinessDate.ToDateTime(TimeOnly.MinValue);
                if (document.DueDate is { } due) _due.Value = due.ToDateTime(TimeOnly.MinValue);
                _due.Checked = document.DueDate is not null;
                _discountType.SelectedIndex = document.DiscountAmount > 0 ? 1 : 0;
                _discount.Text = PurchaseUi.Entry(document.DiscountAmount);
                _paid.Text = PurchaseUi.Entry(document.PaidAmount);
                _note.Text = document.Note ?? "";
            }
            _lines.Apply(document?.Lines ?? [], _products, document is { Status: not 0 });
            _dirty = false;
            _heading.Text = document is null ? "Hóa đơn bán mới"
                : $"{document.Number ?? $"Hóa đơn #{document.Id}"} · {PurchaseUi.Status(document.Status)}";
            ShowStock();
            UpdateTotals();
        }
        finally { _applying = false; }
        UpdateActions();
    }

    private static PurchaseChoice[] CustomerChoices(IEnumerable<PartnerResponse> customers) => customers
        .Select(item => new PurchaseChoice(item.Id, $"{item.Code} · {item.FullName}"))
        .Prepend(new(0, "Khách lẻ")).ToArray();

    private static long? Selected(ComboBox combo) => (combo.SelectedItem as PurchaseChoice)?.Id;

    private static void Bind(ComboBox combo, PurchaseChoice[] entries, long? id, string? fallback = null)
    {
        if (id is { } key && entries.All(item => item.Id != key))
            entries = [.. entries, new PurchaseChoice(key, fallback ?? $"#{key}")];
        PurchaseUi.Bind(combo, entries, nameof(PurchaseChoice.Caption));
        if (id is not null) combo.SelectedItem = entries.First(item => item.Id == id);
    }

    private void FitLabels()
    {
        foreach (var label in new[] { _summary, _stockNotice, _notice })
            label.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 40), 0);
    }

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        bar.Controls.AddRange(controls);
        return bar;
    }

    private static ComboBox Choice(string name, string caption, int width) => new()
    {
        Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList, Width = width
    };

    private static DateTimePicker DateField(string name, string caption) => new()
    {
        Name = name, AccessibleName = caption, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Width = 112
    };

    private static TextBox Entry(string name, string caption, int width, int maxLength) => new()
    {
        Name = name, AccessibleName = caption, PlaceholderText = caption, Width = width, MaxLength = maxLength
    };

    private bool Confirm(string question, string caption) =>
        MessageBox.Show(this, question, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _previewTimer.Dispose();
            _errors.Dispose();
            _closeOnCancellation.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
