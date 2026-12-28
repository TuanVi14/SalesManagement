using System.Globalization;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Desktop.Forms.Catalog;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Purchasing;

internal sealed class PurchaseEditor : Form
{
    private const string Route = PurchasePage.Route;
    private readonly SessionManager _session;
    private readonly PurchasePostRecovery _recovery;
    private readonly CancellationTokenSource _lifetime;
    private CancellationTokenRegistration _closeOnCancellation;
    private readonly Dictionary<long, ProductResponse> _products = [];
    private PurchaseChoice[] _partners = [], _warehouses = [], _accounts = [];
    private readonly Label _heading = new() { Name = "PurchaseHeading", AutoSize = true, Font = new Font("Segoe UI", 15, FontStyle.Bold) };
    private readonly Label _summary = new() { Name = "PurchaseTotals", AutoSize = true, Padding = new Padding(4) };
    private readonly Label _notice = new() { Name = "PurchaseEditorNotice", AutoSize = true, ForeColor = Color.FromArgb(118, 49, 12) };
    private readonly ComboBox _partner = Choice("PurchaseSupplier", "Nhà cung cấp", 235);
    private readonly ComboBox _warehouse = Choice("PurchaseWarehouse", "Kho nhập mặc định cho dòng mới", 190);
    private readonly DateTimePicker _date = DateField("PurchaseDate", "Ngày mua");
    private readonly DateTimePicker _due = DateField("PurchaseDueDate", "Hạn thanh toán");
    private readonly TextBox _product = Entry("PurchaseProductSearch", "Mã, tên hoặc barcode", 210, 250);
    private readonly ComboBox _matches = Choice("PurchaseProductMatches", "Kết quả tìm hàng", 250);
    private readonly PurchaseLines _lines = new();
    private readonly ComboBox _discountType = Choice("PurchaseDiscountType", "Kiểu chiết khấu", 135);
    private readonly TextBox _discount = Entry("PurchaseDiscount", "Chiết khấu", 110, 22);
    private readonly TextBox _paid = Entry("PurchasePaid", "Số tiền thanh toán", 125, 22);
    private readonly ComboBox _cash = Choice("PurchaseCash", "Tài khoản quỹ và phương thức", 228);
    private readonly TextBox _note = Entry("PurchaseNote", "Ghi chú hóa đơn", 290, 1000);
    private readonly Button _find = PurchaseUi.Button("PurchaseProductFind", "Tìm &hàng");
    private readonly Button _add = PurchaseUi.Button("PurchaseAddLine", "&Thêm dòng");
    private readonly Button _replace = PurchaseUi.Button("PurchaseReplaceLine", "Thay hàng");
    private readonly Button _remove = PurchaseUi.Button("PurchaseRemoveLine", "Bỏ &dòng");
    private readonly Button _save = PurchaseUi.Button("PurchaseSave", "&Lưu nháp");
    private readonly Button _post = PurchaseUi.Button("PurchasePost", "&Ghi sổ");
    private readonly Button _reload = PurchaseUi.Button("PurchaseReload", "Tra &cứu hóa đơn");
    private readonly Button _lookup = PurchaseUi.Button("PurchaseLoadLookups", "Tải &danh mục");
    private readonly Button _close = PurchaseUi.Button("PurchaseClose", "Đón&g");
    private PurchaseDocumentResponse? _document;
    private string _lastSearch = "";
    private bool _connected;
    private bool _busy;
    private bool _loaded;
    private bool _dirty;
    private bool _applying;
    private bool _draftUnconfirmed;

    internal PurchaseEditor(SessionManager session, PurchasePostRecovery recovery, PurchaseDocumentResponse? document,
        CancellationToken cancellationToken)
    {
        _session = session;
        _recovery = recovery;
        _document = document;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Name = "PurchaseEditor";
        Text = "Hóa đơn mua hàng";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(1080, 670);
        MinimumSize = new Size(660, 465);
        ShowInTaskbar = false;
        KeyPreview = true;
        _date.Value = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date;
        _due.ShowCheckBox = true;
        _due.Checked = false;
        _discountType.Items.AddRange(["Không chiết khấu", "Số tiền (đ)", "Tỷ lệ (%)"]);
        _discountType.SelectedIndex = 0;
        _discount.Text = _paid.Text = "0";
        _close.DialogResult = DialogResult.Cancel;
        CancelButton = _close;
        var print = PurchaseUi.Button("PurchasePrint", "In — chưa hỗ trợ");
        print.Enabled = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 7, ColumnCount = 1, Padding = new Padding(10) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(_heading, 0, 0);
        layout.Controls.Add(Bar(PurchaseUi.Label("Nhà cung cấp"), _partner, PurchaseUi.Label("Ngày"), _date,
            PurchaseUi.Label("Hạn nợ"), _due, PurchaseUi.Label("Kho"), _warehouse), 0, 1);
        layout.Controls.Add(Bar(_product, _find, _matches, _add, _replace, _remove), 0, 2);
        layout.Controls.Add(_lines, 0, 3);
        var values = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2 };
        values.Controls.Add(_summary, 0, 0);
        values.Controls.Add(Bar(PurchaseUi.Label("Chiết khấu"), _discountType, _discount, PurchaseUi.Label("Thanh toán (đ)"),
            _paid, PurchaseUi.Label("Quỹ"), _cash, _note), 0, 1);
        layout.Controls.Add(values, 0, 4);
        layout.Controls.Add(Bar(_lookup, _reload, _save, _post, print, _close), 0, 5);
        layout.Controls.Add(_notice, 0, 6);
        Controls.Add(layout);

        foreach (var text in new[] { _discount, _paid, _note }) text.TextChanged += (_, _) => MarkEdited();
        _partner.SelectionChangeCommitted += (_, _) => MarkEdited();
        _cash.SelectionChangeCommitted += (_, _) => MarkEdited();
        _discountType.SelectedIndexChanged += (_, _) => MarkEdited();
        _date.ValueChanged += (_, _) => MarkEdited();
        _due.ValueChanged += (_, _) => MarkEdited();
        _lines.LinesChanged += MarkEdited;
        _lines.SelectionChanged += (_, _) => UpdateActions();
        _product.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (_add.Enabled && _lastSearch == _product.Text.Trim()) AddLine();
            else await SearchAsync(addExact: true);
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
        _find.Click += async (_, _) => await SearchAsync(addExact: false);
        _add.Click += (_, _) => AddLine();
        _replace.Click += (_, _) =>
        {
            if (!CanEdit || _matches.SelectedItem is not PurchaseChoice choice ||
                !_products.TryGetValue(choice.Id, out var item)) return;
            if (MessageBox.Show(this, "Thay hàng trên dòng chọn? Số lượng và đơn giá sẽ đặt lại.",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            _lines.ReplaceCurrent(item, _lastSearch);
        };
        _remove.Click += (_, _) => _lines.RemoveCurrent();
        _lookup.Click += async (_, _) => await LoadLookupsAsync();
        _reload.Click += async (_, _) => await ReloadAsync();
        _save.Click += async (_, _) => await SaveAsync();
        _post.Click += async (_, _) => await PostAsync();
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.F2 && _product.CanFocus) { _product.Focus(); e.Handled = true; }
            if (e.KeyCode == Keys.F3 && _partner.CanFocus) { _partner.Focus(); e.Handled = true; }
            if (e.Control && e.KeyCode == Keys.S && _save.Enabled)
            {
                e.SuppressKeyPress = true;
                await SaveAsync();
            }
        };
        FormClosing += (_, e) =>
        {
            if (_lifetime.IsCancellationRequested || e.CloseReason != CloseReason.UserClosing) return;
            if (_busy) e.Cancel = true;
            else if (_dirty && !_draftUnconfirmed &&
                MessageBox.Show(this, "Đóng và bỏ các thay đổi chưa lưu?", Text, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) e.Cancel = true;
        };
        Shown += async (_, _) =>
        {
            _closeOnCancellation = _lifetime.Token.Register(() =>
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(() => { if (!IsDisposed) Close(); });
            });
            var work = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, work.Width - 24), Math.Min(Height, work.Height - 24));
            if (_connected) await LoadLookupsAsync();
        };
        ApplyDocument(document);
    }

    internal SessionExpiredException? Expired { get; private set; }

    internal void UpdateConnection(bool connected)
    {
        _connected = connected;
        UpdateActions();
    }

    private bool CanEdit => _loaded && (_document?.Status ?? 0) == 0 && !_draftUnconfirmed &&
        (_document is null || _recovery.DocumentId != _document.Id);

    private void UpdateActions()
    {
        var editable = CanEdit && !_busy;
        var online = _connected && !_busy;
        _partner.Enabled = _warehouse.Enabled = _date.Enabled = _due.Enabled = _note.Enabled = editable;
        _discountType.Enabled = _paid.Enabled = _cash.Enabled = editable;
        _discount.Enabled = editable && _discountType.SelectedIndex > 0;
        _lines.ReadOnly = !editable;
        _product.Enabled = _matches.Enabled = editable;
        _find.Enabled = editable && online;
        _add.Enabled = editable && _matches.SelectedItem is not null && _lines.RowCount < 500;
        _replace.Enabled = editable && _matches.SelectedItem is not null && _lines.CurrentRow is not null;
        _remove.Enabled = editable && _lines.CurrentRow is not null;
        _save.Enabled = editable && online && (_document is null || _dirty);
        _post.Enabled = editable && online && !_dirty && _document?.Status == 0 && _recovery.DocumentId is null;
        _reload.Enabled = online && _document is not null;
        _lookup.Enabled = online && !_loaded;
        _close.Enabled = !_busy;
    }

    private Task LoadLookupsAsync() => RunAsync(async ct =>
    {
        var suppliers = await PurchaseUi.LookupAsync<PartnerResponse>(_session, "partners?partnerRole=supplier", ct);
        var warehouses = await PurchaseUi.LookupAsync<CatalogItem>(_session, "warehouses", ct);
        var units = await PurchaseUi.LookupAsync<CatalogItem>(_session, "units", ct);
        var accounts = await PurchaseUi.LookupAsync<CatalogItem>(_session, "cash-accounts", ct);
        ct.ThrowIfCancellationRequested();
        _partners = suppliers.Where(item => item.IsSupplier).Select(item => new PurchaseChoice(item.Id, $"{item.Code} · {item.FullName}")).ToArray();
        _warehouses = warehouses.Select(item => new PurchaseChoice(item.Id, $"{item.Code} · {item.Name}")).ToArray();
        _accounts = accounts.Select(item => new PurchaseChoice(item.Id,
            $"{item.Name} · {(item.Method == 1 ? "Tiền mặt" : "Chuyển khoản")}")).Prepend(new(0, "Không thanh toán")).ToArray();
        _lines.LoadChoices(_warehouses, units.Select(item => new PurchaseChoice(item.Id, item.Name)).ToArray());
        if (_document?.Status == 0)
        {
            foreach (var id in _document.Lines.Select(line => line.ProductId).Distinct())
            {
                try
                {
                    _products[id] = await PurchaseUi.RequestAsync<ProductResponse>(_session, HttpMethod.Get, $"products/{id}", null, ct);
                }
                catch (HttpRequestException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound) { }
            }
        }
        ct.ThrowIfCancellationRequested();
        _loaded = true;
        ApplyDocument(_document, warehouses.FirstOrDefault(item => item.IsDefault)?.Id);
        _notice.Text = _document?.Status == 1 ? "Hóa đơn đã ghi sổ." : "Nhập số bằng dấu phẩy thập phân. Chọn quỹ khi thanh toán.";
    });

    private Task SearchAsync(bool addExact) => RunAsync(async ct =>
    {
        if (!CanEdit) return;
        var search = _product.Text.Trim();
        if (search.Length == 0) { _notice.Text = "Nhập mã, tên hoặc barcode để tìm hàng."; return; }
        var data = await PurchaseUi.RequestAsync<PagedResult<ProductResponse>>(_session, HttpMethod.Get,
            "products?isActive=true&pageSize=50&sort=name&search=" + Uri.EscapeDataString(search), null, ct);
        ct.ThrowIfCancellationRequested();
        _lastSearch = search;
        var options = data.Items.Select(item => new PurchaseChoice(item.Id, $"{item.Code} · {item.Name}")).ToArray();
        foreach (var product in data.Items) _products[product.Id] = product;
        PurchaseUi.Bind(_matches, options, nameof(PurchaseChoice.Caption));
        var exact = data.Items.FirstOrDefault(item => item.Code.Equals(search, StringComparison.OrdinalIgnoreCase) ||
            item.Units.Any(unit => unit.IsActive && string.Equals(unit.Barcode, search, StringComparison.OrdinalIgnoreCase)));
        if (exact is not null) _matches.SelectedItem = options.First(item => item.Id == exact.Id);
        else if (options.Length > 0) _matches.SelectedIndex = 0;
        _notice.Text = options.Length == 0 ? "Không tìm thấy hàng đang sử dụng."
            : data.TotalCount > options.Length ? "Hiện 50 kết quả. Thu hẹp từ khóa để tìm hàng khác."
            : $"Có {options.Length} kết quả.";
        if (addExact && exact is not null)
        {
            AddLine();
            BeginInvoke(() =>
            {
                if (IsDisposed || _lines.ReadOnly) return;
                _lines.Focus();
                _lines.BeginEdit(selectAll: true);
            });
        }
        else if (options.Length > 0) _matches.Focus();
    });

    private void AddLine()
    {
        if (!CanEdit || _matches.SelectedItem is not PurchaseChoice choice || !_products.TryGetValue(choice.Id, out var item)) return;
        _lines.AddProduct(item, Selected(_warehouse), _lastSearch);
        _notice.Text = "Đã thêm dòng. Nhập số lượng và đơn giá mua.";
    }

    private async Task SaveAsync()
    {
        if (!_save.Enabled || !TryBuild(out var request)) return;
        var id = _document?.Id;
        await RunAsync(async ct =>
        {
            var document = await PurchaseUi.RequestAsync<PurchaseDocumentResponse>(_session,
                id is null ? HttpMethod.Post : HttpMethod.Patch, id is null ? Route : $"{Route}/{id}", request, ct);
            ct.ThrowIfCancellationRequested();
            ApplyDocument(document);
            _notice.Text = $"Đã lưu nháp #{document.Id}. Kiểm tra số tiền server tính trước khi ghi sổ.";
        }, () =>
        {
            _draftUnconfirmed = true;
            if (id is null) _recovery.NewDraftUnconfirmed = true;
            _notice.Text = id is null ? "Chưa xác định kết quả lưu. Đóng cửa sổ và kiểm tra danh sách nháp."
                : "Chưa xác định kết quả lưu. Tra cứu lại hóa đơn.";
        });
    }

    private async Task PostAsync()
    {
        if (!_post.Enabled || _document is not { Status: 0 } draft ||
            MessageBox.Show(this, $"Ghi sổ hóa đơn #{draft.Id} với tổng {PurchaseUi.Amount(draft.Total)} đ?",
                "Xác nhận ghi sổ mua hàng", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        await RunAsync(async ct =>
        {
            _recovery.DocumentId = draft.Id;
            PurchaseDocumentResponse posted;
            try
            {
                posted = await PurchaseUi.RequestAsync<PurchaseDocumentResponse>(_session, HttpMethod.Post, $"{Route}/{draft.Id}/post",
                    new PostPurchaseRequest(draft.RowVersion), ct, PurchasePostRecovery.KeyFor(draft.Id));
            }
            catch (Exception exception) when (ApiFailure.IsExpected(exception) && !PurchaseUi.IsUnconfirmed(exception))
            {
                _recovery.DocumentId = null;
                throw;
            }
            ct.ThrowIfCancellationRequested();
            _recovery.DocumentId = null;
            ApplyDocument(posted);
            _notice.Text = $"Đã ghi sổ hóa đơn {posted.Number}.";
        }, () =>
        {
            _notice.Text = $"Chưa xác định kết quả ghi sổ #{draft.Id}. Tra cứu hóa đơn trước khi gửi lại.";
        });
    }

    private Task ReloadAsync() => RunAsync(async ct =>
    {
        if (_document is null) return;
        if (_dirty && !_draftUnconfirmed && MessageBox.Show(this, "Tải lại và bỏ các thay đổi chưa lưu?", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        var current = await PurchaseUi.RequestAsync<PurchaseDocumentResponse>(_session, HttpMethod.Get,
            $"{Route}/{_document.Id}", null, ct);
        ct.ThrowIfCancellationRequested();
        _draftUnconfirmed = false;
        if (_recovery.DocumentId == current.Id) _recovery.DocumentId = null;
        ApplyDocument(current);
        _notice.Text = current.Status == 1 ? $"Hóa đơn {current.Number} đã ghi sổ." : $"Hóa đơn #{current.Id} đang ở trạng thái {PurchaseUi.Status(current.Status)}.";
    });

    private void ApplyDocument(PurchaseDocumentResponse? document, long? defaultWarehouse = null)
    {
        _applying = true;
        try
        {
            _document = document;
            Bind(_partner, _partners, document?.PartnerId, document?.PartnerName);
            var warehouse = Selected(_warehouse) ?? defaultWarehouse ?? document?.Lines.FirstOrDefault()?.WarehouseId;
            Bind(_warehouse, _warehouses, warehouse);
            Bind(_cash, _accounts, document?.CashAccountId ?? 0);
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
            _heading.Text = document is null ? "Hóa đơn mua mới"
                : $"{document.Number ?? $"Hóa đơn #{document.Id}"} · {PurchaseUi.Status(document.Status)}";
            UpdateTotals();
        }
        finally { _applying = false; }
        UpdateActions();
    }

    private bool TryBuild(out PurchaseDraftRequest? request)
    {
        request = null;
        if (Selected(_partner) is not { } partner) return Reject(_partner, "Chọn nhà cung cấp.");
        var date = DateOnly.FromDateTime(_date.Value);
        var due = _due.Checked ? (DateOnly?)DateOnly.FromDateTime(_due.Value) : null;
        if (due < date) return Reject(_due, "Hạn thanh toán không được trước ngày mua.");
        if (!TryDiscount(out var amount, out var percent)) return Reject(_discount, "Kiểm tra chiết khấu. Tỷ lệ từ 0 đến 100.");
        if (!TryVnd(_paid.Text, out var paid)) return Reject(_paid, "Nhập số tiền thanh toán bằng đồng nguyên không âm.");
        var cash = paid == 0 ? null : Selected(_cash);
        if (paid > 0 && cash is null or 0) return Reject(_cash, "Chọn quỹ để thanh toán.");
        if (!_lines.TryRead(out var rows, out var error)) return Reject(_lines, error!);
        request = new PurchaseDraftRequest(partner, date, due, string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim(),
            amount, percent, paid, cash, rows, _document?.RowVersion);
        return true;
    }

    private bool TryDiscount(out decimal? amount, out decimal? percent)
    {
        amount = percent = null;
        if (_discountType.SelectedIndex == 0) return true;
        if (_discountType.SelectedIndex == 1 && TryVnd(_discount.Text, out var value)) { amount = value; return true; }
        if (_discountType.SelectedIndex == 2 && CatalogPages.TryAmount(_discount.Text, out value) && value <= 100)
        { percent = value; return true; }
        return false;
    }

    private static bool TryVnd(string input, out decimal value) =>
        decimal.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value)
        && value <= 9_999_999_999_999_999_999m;

    private bool Reject(Control control, string message)
    {
        _notice.Text = message;
        control.Focus();
        return false;
    }

    private void MarkEdited()
    {
        if (_applying) return;
        _dirty = true;
        _lines.ClearOfficialLineAmounts();
        UpdateTotals();
        UpdateActions();
    }

    private void UpdateTotals()
    {
        if (!_dirty && _document is { } doc)
        {
            _summary.Text = Totals("Server", doc.Subtotal, doc.DiscountAmount, doc.Total, doc.PaidAmount, doc.OutstandingAmount);
            if (doc.PaymentNumber is { } payment) _summary.Text += $" · Phiếu chi {payment}";
            return;
        }
        if (_lines.PreviewSubtotal() is not { } subtotal || !TryDiscount(out var amount, out var percent) || !TryVnd(_paid.Text, out var paid))
        {
            _summary.Text = "Dự kiến · Kiểm tra số lượng, đơn giá, chiết khấu và thanh toán.";
            return;
        }
        try
        {
            var discount = amount ?? decimal.Round(subtotal * ((percent ?? 0m) / 100), 0, MidpointRounding.AwayFromZero);
            var total = subtotal - discount;
            if (discount > subtotal || paid > total)
            {
                _summary.Text = "Dự kiến · Chiết khấu vượt tiền hàng hoặc thanh toán vượt tổng hóa đơn.";
                return;
            }
            _summary.Text = Totals("Dự kiến", subtotal, discount, total, paid, total - paid);
        }
        catch (OverflowException) { _summary.Text = "Dự kiến · Tổng số tiền vượt giới hạn."; }
    }

    private async Task RunAsync(Func<CancellationToken, Task> action, Action? onUnknown = null)
    {
        if (_busy || !_connected || IsDisposed) return;
        _busy = true;
        _notice.Text = "Đang xử lý…";
        UpdateActions();
        var ct = _lifetime.Token;
        try { await action(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (SessionExpiredException exception)
        {
            Expired = exception;
            _busy = false;
            _dirty = false;
            DialogResult = DialogResult.Abort;
        }
        catch (Exception exception) when (ApiFailure.IsExpected(exception))
        {
            if (!IsDisposed)
            {
                if (onUnknown is not null && PurchaseUi.IsUnconfirmed(exception))
                {
                    onUnknown();
                    if (exception is CatalogProblemException { Code: "stale_row_version" })
                        _notice.Text = PurchaseUi.Failure(exception);
                }
                else _notice.Text = PurchaseUi.Failure(exception);
            }
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) UpdateActions();
        }
    }

    private static string Totals(string label, decimal subtotal, decimal discount, decimal total, decimal paid, decimal debt) =>
        $"{label} · Tiền hàng {PurchaseUi.Amount(subtotal)} đ · CK {PurchaseUi.Amount(discount)} đ ({PurchaseUi.Amount(subtotal == 0 ? 0 : decimal.Round(discount / subtotal * 100, 2, MidpointRounding.AwayFromZero))}%) · Tổng {PurchaseUi.Amount(total)} đ"
        + $" · Thanh toán {PurchaseUi.Amount(paid)} đ · Phải trả {PurchaseUi.Amount(debt)} đ";

    private static long? Selected(ComboBox combo) => (combo.SelectedItem as PurchaseChoice)?.Id;

    private static void Bind(ComboBox combo, PurchaseChoice[] entries, long? id, string? fallback = null)
    {
        if (id is { } key && entries.All(item => item.Id != key))
            entries = [.. entries, new PurchaseChoice(key, fallback ?? $"#{key}")];
        PurchaseUi.Bind(combo, entries, nameof(PurchaseChoice.Caption));
        if (id is not null) combo.SelectedItem = entries.First(item => item.Id == id);
    }

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange(controls);
        return bar;
    }

    private static ComboBox Choice(string name, string caption, int width) => new()
    {
        Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList, Width = width,
        AutoCompleteSource = AutoCompleteSource.ListItems, AutoCompleteMode = AutoCompleteMode.SuggestAppend
    };

    private static DateTimePicker DateField(string name, string caption) => new()
    {
        Name = name, AccessibleName = caption, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Width = 112
    };

    private static TextBox Entry(string name, string caption, int width, int maxLength) => new()
    {
        Name = name, AccessibleName = caption, PlaceholderText = caption, Width = width, MaxLength = maxLength
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _closeOnCancellation.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
