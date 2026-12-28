using SalesManagement.Contracts.Returning;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Returning;

internal sealed partial class ReturnEditor : Form
{
    private readonly SessionManager _session;
    private readonly string _kind;
    private readonly ReturnPostRecovery _recovery;
    private readonly bool _canRefund;
    private readonly bool _canReadCost;
    private readonly Func<string, bool> _confirm;
    private readonly CancellationTokenSource _lifetime;
    private CancellationTokenRegistration _closeOnCancellation;
    private readonly Label _heading = PurchaseUi.Label("");
    private readonly Label _originHeading = PurchaseUi.Label("Chọn hóa đơn gốc đã ghi sổ.");
    private readonly TextBox _originSearch = Entry("ReturnOriginSearch", "Số hóa đơn gốc hoặc tên đối tác", 240, 250);
    private readonly Button _findOrigin = PurchaseUi.Button("ReturnFindOrigin", "&Tìm hóa đơn gốc");
    private readonly ComboBox _originChoice = Choice("ReturnOriginChoice", "Hóa đơn gốc tìm thấy", 280);
    private readonly Button _selectOrigin = PurchaseUi.Button("ReturnSelectOrigin", "&Chọn hóa đơn gốc");
    private readonly DateTimePicker _date = ReturnUi.DateField("ReturnDate", "Ngày trả hàng");
    private readonly TextBox _note = Entry("ReturnNote", "Lý do hoặc ghi chú", 340, 1000);
    private readonly DataGridView _grid = ReturnUi.Grid("ReturnLines", "Dòng gốc và lượng trả");
    private readonly ComboBox _cash = Choice("ReturnCash", "Tài khoản quỹ hoàn tiền", 245);
    private readonly Label _outstanding = NamedLabel("ReturnOutstanding");
    private readonly Label _total = NamedLabel("ReturnTotal");
    private readonly Label _debt = NamedLabel("ReturnDebtReduction");
    private readonly Label _refund = NamedLabel("ReturnRefund");
    private readonly Label _variance = NamedLabel("ReturnVariance");
    private readonly Label _notice = NamedLabel("ReturnNotice");
    private readonly Button _preview = PurchaseUi.Button("ReturnPreview", "&Xem trước");
    private readonly Button _reload = PurchaseUi.Button("ReturnReload", "Tra &cứu phiếu");
    private readonly Button _save = PurchaseUi.Button("ReturnSave", "&Lưu nháp");
    private readonly Button _post = PurchaseUi.Button("ReturnPost", "&Ghi sổ");
    private readonly Button _retry = PurchaseUi.Button("ReturnRetry", "&Thử lại ghi sổ");
    private readonly Button _close = PurchaseUi.Button("ReturnClose", "Đón&g");
    private ReturnDocumentResponse? _document;
    private ReturnOriginResponse? _origin;
    private ReturnPreviewResponse? _quote;
    private bool _quoteStale;
    private bool _connected;
    private bool _busy;
    private bool _applying;
    private bool _dirty;
    private bool _mustLookup;
    private bool _accountsLoaded;
    private bool _initialized;

    internal ReturnEditor(SessionManager session, string kind, ReturnPostRecovery recovery, bool canRefund, bool canReadCost,
        ReturnDocumentResponse? document, CancellationToken cancellationToken, Func<string, bool>? confirm = null)
    {
        _session = session;
        _kind = kind;
        _recovery = recovery;
        _canRefund = canRefund;
        _canReadCost = canReadCost;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _confirm = confirm ?? Ask;
        Text = ReturnUi.KindCaption(kind);
        Name = "ReturnEditor";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(1150, 650);
        MinimumSize = new Size(670, 475);
        ShowInTaskbar = false;
        _date.Value = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date;
        _close.DialogResult = DialogResult.Cancel;
        CancelButton = _close;
        _originChoice.Format += (_, e) =>
        {
            if (e.ListItem is ReturnOriginSummary item)
                e.Value = $"{item.Number ?? $"#{item.Id}"} · {item.BusinessDate:dd/MM/yyyy} · {item.PartnerName ?? "Khách lẻ"}";
        };
        _originChoice.FormattingEnabled = true;

        ReturnUi.Column(_grid, "ReturnProduct", "Hàng theo hóa đơn gốc", 192);
        ReturnUi.Column(_grid, "ReturnUnit", "Đơn vị gốc", 90);
        ReturnUi.Column(_grid, "ReturnFactor", "Hệ số", 64, numeric: true);
        ReturnUi.Column(_grid, "ReturnOriginalQuantity", "Lượng gốc", 85, numeric: true);
        ReturnUi.Column(_grid, "ReturnOriginalBase", "Gốc (cơ sở)", 90, numeric: true);
        ReturnUi.Column(_grid, "ReturnReturnedBase", "Đã trả (cơ sở)", 97, numeric: true);
        ReturnUi.Column(_grid, "ReturnRemainingBase", "Còn trả (cơ sở)", 103, numeric: true);
        ReturnUi.Column(_grid, "ReturnQuantity", "Lượng trả", 87, numeric: true);
        ReturnUi.Column(_grid, "ReturnNet", "Giá trị trả (đ)", 111, numeric: true);
        ReturnUi.Column(_grid, "ReturnCost", "Giá vốn (đ)", 106, numeric: true);
        _grid.Columns["ReturnQuantity"]!.ReadOnly = false;
        _grid.Columns["ReturnCost"]!.Visible = _canReadCost;
        _grid.Columns["ReturnQuantity"]!.DefaultCellStyle.BackColor = Color.FromArgb(238, 247, 255);
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        _grid.ShowCellToolTips = true;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 9, ColumnCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < layout.RowCount; row++)
            layout.RowStyles.Add(new RowStyle(row == 4 ? SizeType.Percent : SizeType.AutoSize, row == 4 ? 100 : 0));
        layout.Controls.Add(_heading, 0, 0);
        layout.Controls.Add(ReturnUi.Bar(_originSearch, _findOrigin, _originChoice, _selectOrigin), 0, 1);
        layout.Controls.Add(_originHeading, 0, 2);
        layout.Controls.Add(ReturnUi.Bar(PurchaseUi.Label("Ngày trả"), _date, _note), 0, 3);
        layout.Controls.Add(_grid, 0, 4);
        layout.Controls.Add(ReturnUi.Bar(_outstanding, _total, _debt, _refund, _variance), 0, 5);
        layout.Controls.Add(ReturnUi.Bar(PurchaseUi.Label("Quỹ hoàn tiền"), _cash), 0, 6);
        layout.Controls.Add(_notice, 0, 7);
        layout.Controls.Add(ReturnUi.Bar(_preview, _reload, _save, _post, _retry, _close), 0, 8);
        Controls.Add(layout);

        _findOrigin.Click += async (_, _) => await FindOriginsAsync();
        _selectOrigin.Click += async (_, _) => await SelectOriginAsync();
        _originSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyData != Keys.Enter || !_findOrigin.Enabled) return;
            e.SuppressKeyPress = true;
            await FindOriginsAsync();
        };
        _originChoice.KeyDown += async (_, e) =>
        {
            if (e.KeyData != Keys.Enter || !_selectOrigin.Enabled) return;
            e.SuppressKeyPress = true;
            await SelectOriginAsync();
        };
        _originChoice.SelectedIndexChanged += (_, _) => UpdateActions();
        _note.TextChanged += (_, _) => MarkEdited();
        _date.ValueChanged += (_, _) => MarkEdited();
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == _grid.Columns["ReturnQuantity"]!.Index) MarkEdited();
        };
        _grid.CellValidating += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != _grid.Columns["ReturnQuantity"]!.Index || !CanEdit) return;
            var text = Convert.ToString(e.FormattedValue)?.Trim() ?? "";
            var valid = text.Length == 0 || ReturnUi.TryQuantity(text, out decimal _);
            _grid.Rows[e.RowIndex].ErrorText = valid ? "" : "Nhập lượng không âm, tối đa sáu chữ số thập phân.";
            e.Cancel = !valid;
        };
        _preview.Click += async (_, _) => await PreviewAsync();
        _reload.Click += async (_, _) => await ReloadAsync();
        _save.Click += async (_, _) => await SaveAsync();
        _post.Click += async (_, _) => await PostAsync();
        _retry.Click += async (_, _) => await RetryAsync();
        Resize += (_, _) => FitLabels();
        FitLabels();
        FormClosing += (_, e) =>
        {
            if (_lifetime.IsCancellationRequested || e.CloseReason != CloseReason.UserClosing) return;
            if (_busy) e.Cancel = true;
            else if (_dirty && !_recovery.NewDraftUnconfirmed && !_confirm("Bỏ các thay đổi chưa lưu và đóng phiếu?")) e.Cancel = true;
        };
        Shown += async (_, _) =>
        {
            _closeOnCancellation = _lifetime.Token.Register(() =>
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(() => { if (!IsDisposed) Close(); });
            });
            var work = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, work.Width - 24), Math.Min(Height, work.Height - 24));
            if (_connected) await InitializeAsync();
        };
        ApplyDocument(document, null);
    }

    internal SessionExpiredException? Expired { get; private set; }

    internal void UpdateConnection(bool connected)
    {
        var resumed = !_connected && connected;
        _connected = connected;
        if (!connected && !_busy) _notice.Text = "Mất kết nối máy chủ. Ghi sổ cần kết nối.";
        else if (resumed && Visible && !_initialized) _ = InitializeAsync();
        UpdateActions();
    }

    private bool IsPending => _document is not null && _recovery.Pending?.DocumentId == _document.Id;
    private bool CanEdit => (_document?.Status ?? 0) == 0 && !IsPending &&
        !_mustLookup && !_recovery.NewDraftUnconfirmed;
    private decimal? CurrentRefund => _quote?.RefundAmount ?? (_quoteStale ? null : _document?.RefundAmount);

    private void UpdateActions()
    {
        var editable = CanEdit && !_busy;
        var ready = _connected && !_busy;
        var canSearch = editable && ready;
        _originSearch.Enabled = _findOrigin.Enabled = _originChoice.Enabled = canSearch;
        _selectOrigin.Enabled = canSearch && _originChoice.SelectedItem is ReturnOriginSummary;
        _date.Enabled = _note.Enabled = editable;
        _grid.ReadOnly = !editable || _origin is null;
        _cash.Enabled = editable && ready && _canRefund && (CurrentRefund ?? 0) > 0 && _accountsLoaded;
        _preview.Enabled = editable && ready && _origin is not null;
        _save.Enabled = editable && ready && _origin is not null && (_document is null || _dirty);
        _post.Enabled = editable && ready && _origin is not null && !_dirty && _document is { Status: 0 }
            && _recovery.Pending is null && (_canRefund || (CurrentRefund ?? 0) == 0);
        _reload.Enabled = ready && _document is not null;
        _retry.Visible = IsPending;
        _retry.Enabled = ready && IsPending && _recovery.Pending is { CheckedDraft: true } pending
            && (_canRefund || pending.Request.ConfirmedRefundAmount is null or 0);
        _close.Enabled = !_busy;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F2 when _originSearch.CanFocus:
                _originSearch.Focus();
                return true;
            case Keys.Control | Keys.S:
                if (_save.Enabled) _ = SaveAsync();
                return true;
            case Keys.Control | Keys.Enter:
                if (_post.Enabled && !_grid.IsCurrentCellInEditMode) _ = PostAsync();
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private void FitLabels()
    {
        foreach (var label in new[] { _heading, _originHeading, _outstanding, _total, _debt, _refund, _variance, _notice })
            label.MaximumSize = new Size(Math.Max(180, ClientSize.Width - 36), 0);
    }

    private bool Ask(string question) => MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private static Label NamedLabel(string name) => new() { Name = name, AutoSize = true, Anchor = AnchorStyles.Left };

    private static ComboBox Choice(string name, string caption, int width) => new()
    {
        Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList, Width = width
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
