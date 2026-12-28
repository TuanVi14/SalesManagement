using System.Globalization;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Purchasing;
using SalesManagement.Desktop.Forms.Returning;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Payments;

internal sealed partial class PaymentEditor : Form
{
    private const decimal MaxVnd = 9_999_999_999_999_999_999m;
    private const string AllocatedColumn = "PaymentAllocated";
    private readonly SessionManager _session;
    private readonly PaymentRecovery _recovery;
    private readonly bool _canReadCash;
    private readonly Func<string, bool> _confirm;
    private readonly CancellationTokenSource _lifetime;
    private CancellationTokenRegistration _closeOnCancellation;
    private readonly ToolTip _tip = new();
    private readonly ComboBox _purpose = Choice("PaymentPurpose", "Mục đích", 175);
    private readonly ComboBox _partner = Choice("PaymentPartner", "Đối tác", 245);
    private readonly ComboBox _cash = Choice("PaymentCash", "Tài khoản quỹ", 210);
    private readonly DateTimePicker _date = ReturnUi.DateField("PaymentDate", "Ngày chứng từ");
    private readonly TextBox _amount = Entry("PaymentAmount", "Số tiền (đ)", 150, 25);
    private readonly TextBox _note = Entry("PaymentNote", "Diễn giải", 365, 1000);
    private readonly Label _status = NamedLabel("PaymentStatus");
    private readonly Label _number = NamedLabel("PaymentNumber");
    private readonly Label _notice = NamedLabel("PaymentNotice");
    private readonly Label _unallocated = NamedLabel("PaymentUnallocated");
    private readonly Label _cashBalance = NamedLabel("PaymentCashBalance");
    private readonly DataGridView _debts = ReturnUi.Grid("PaymentDebts", "Khoản nợ và phân bổ");
    private readonly Button _loadDebts = PurchaseUi.Button("PaymentLoadDebts", "Tải &khoản nợ");
    private readonly Button _fifo = PurchaseUi.Button("PaymentFifo", "Gợi ý &FIFO");
    private readonly Button _save = PurchaseUi.Button("PaymentSave", "&Lưu nháp");
    private readonly Button _post = PurchaseUi.Button("PaymentPost", "&Ghi sổ");
    private readonly Button _reload = PurchaseUi.Button("PaymentReload", "Tra &cứu phiếu");
    private readonly Button _retry = PurchaseUi.Button("PaymentRetry", "&Thử lại ghi sổ");
    private readonly Button _close = PurchaseUi.Button("PaymentClose", "Đón&g");
    private readonly FlowLayoutPanel _debtActions;
    private readonly TableLayoutPanel _layout;
    private PaymentResponse? _document;
    private IReadOnlyList<OpenDebtResponse> _openDebts = [];
    private List<PurchaseChoice> _partners = [];
    private List<PurchaseChoice> _accounts = [];
    private short _purposeValue;
    private long? _partnerValue;
    private short? _loadedPartnerPurpose;
    private (long AccountId, decimal Balance)? _observedCash;
    private bool _connected;
    private bool _initialized;
    private bool _busy;
    private bool _applying;
    private bool _dirty;
    private bool _mustLookup;
    private bool _retryChecked;

    internal PaymentEditor(SessionManager session, IReadOnlyList<short> purposes, PaymentRecovery recovery,
        bool canReadCash, PaymentResponse? document, CancellationToken lifetime, Func<string, bool>? confirm = null)
    {
        _session = session;
        _recovery = recovery;
        _canReadCash = canReadCash;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _confirm = confirm ?? Ask;
        Name = "PaymentEditor";
        AccessibleName = Text = "Phiếu thu chi";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(985, 615);
        MinimumSize = new Size(650, 445);
        ShowInTaskbar = false;

        _date.Value = PaymentUi.Today.ToDateTime(TimeOnly.MinValue);
        _amount.TextAlign = HorizontalAlignment.Right;
        _close.CausesValidation = false;
        _close.DialogResult = DialogResult.Cancel;
        CancelButton = _close;
        _purpose.DisplayMember = nameof(PurposeChoice.Caption);
        _purpose.ValueMember = nameof(PurposeChoice.Value);
        _purpose.DataSource = purposes.Select(purpose => new PurposeChoice(purpose, PaymentUi.PurposeCaption(purpose))).ToArray();
        _purposeValue = document?.Purpose ?? purposes[0];
        ConfigureChoice(_partner);
        ConfigureChoice(_cash);
        ConfigureGrid();

        _debtActions = ReturnUi.Bar(_loadDebts, _fifo, _unallocated);
        _layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 8, ColumnCount = 1, Padding = new Padding(8) };
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < _layout.RowCount; row++)
            _layout.RowStyles.Add(row == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        _layout.Controls.Add(ReturnUi.Bar(_status, _number), 0, 0);
        _layout.Controls.Add(ReturnUi.Bar(PurchaseUi.Label("Mục đích"), _purpose, PurchaseUi.Label("Ngày"), _date,
            PurchaseUi.Label("Số tiền (đ)"), _amount), 0, 1);
        _layout.Controls.Add(ReturnUi.Bar(PurchaseUi.Label("Đối tác"), _partner, PurchaseUi.Label("Quỹ"), _cash), 0, 2);
        _layout.Controls.Add(ReturnUi.Bar(PurchaseUi.Label("Diễn giải"), _note), 0, 3);
        _layout.Controls.Add(_debts, 0, 4);
        _layout.Controls.Add(_debtActions, 0, 5);
        _layout.Controls.Add(ReturnUi.Bar(_cashBalance, _notice), 0, 6);
        _layout.Controls.Add(ReturnUi.Bar(_save, _post, _reload, _retry, _close), 0, 7);
        Controls.Add(_layout);

        _purpose.SelectedValueChanged += async (_, _) => await PurposeChangedAsync();
        _partner.SelectedValueChanged += (_, _) => PartnerChanged();
        _cash.SelectedValueChanged += (_, _) => { if (!_applying) MarkEdited(); ApplyToolTips(); };
        _date.ValueChanged += (_, _) => MarkEdited();
        _note.TextChanged += (_, _) => { MarkEdited(); ApplyToolTips(); };
        _amount.TextChanged += (_, _) => { MarkEdited(); UpdateAmounts(); };
        _amount.Validated += (_, _) =>
        {
            if (TryMoney(_amount.Text, out var value)) _amount.Text = PurchaseUi.Amount(value);
        };
        _loadDebts.Click += async (_, _) => await LoadDebtsAsync();
        _fifo.Click += async (_, _) => await SuggestAsync();
        _save.Click += async (_, _) => await SaveAsync();
        _post.Click += async (_, _) => await PostAsync();
        _reload.Click += async (_, _) => await ReloadAsync();
        _retry.Click += async (_, _) => await RetryAsync();
        Resize += (_, _) => FitLabels();
        FormClosing += (_, e) =>
        {
            if (_lifetime.IsCancellationRequested || Expired is not null || e.CloseReason != CloseReason.UserClosing) return;
            if (_busy || (_dirty && !_recovery.NewDraftUnconfirmed && !_confirm("Bỏ thay đổi chưa lưu và đóng phiếu?")))
                e.Cancel = true;
        };
        Shown += async (_, _) =>
        {
            _closeOnCancellation = _lifetime.Token.Register(CloseAfterCancellation);
            var work = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, work.Width - 24), Math.Min(Height, work.Height - 24));
            if (_connected) await InitializeAsync();
        };
        ApplyDocument(document, []);
        FitLabels();
    }

    internal SessionExpiredException? Expired { get; private set; }

    internal void UpdateConnection(bool connected)
    {
        _connected = connected;
        if (!connected && !_busy) _notice.Text = "Mất kết nối máy chủ.";
        else if (connected && Visible && !_initialized) _ = InitializeAsync();
        UpdateActions();
    }

    private bool IsDebt => _purposeValue is 1 or 2;
    private bool IsDraft => _document is null || _document.Status == 0;
    private bool HasOwnPending => _document is { } document && document.Id == _recovery.Pending?.Id;
    private bool CanEdit => IsDraft && !_mustLookup && !HasOwnPending && !_recovery.NewDraftUnconfirmed;
    private long? AccountId => _cash.SelectedValue is long id && id > 0 ? id : null;
    private DateOnly BusinessDate => DateOnly.FromDateTime(_date.Value);

    private void UpdateActions()
    {
        var ready = _connected && !_busy;
        var edit = CanEdit && !_busy && _initialized;
        _purpose.Enabled = edit && _document is null && _purpose.Items.Count > 1;
        _partner.Enabled = edit && ready && _loadedPartnerPurpose == _purposeValue;
        _cash.Enabled = edit && ready;
        _date.Enabled = edit;
        _note.ReadOnly = _amount.ReadOnly = !edit;
        _debts.ReadOnly = !edit;
        _loadDebts.Enabled = _fifo.Enabled = edit && ready && IsDebt && _partnerValue is not null;
        _save.Enabled = edit && ready && (_document is null || _dirty);
        _post.Enabled = edit && ready && !_dirty && _document is { Status: 0 } && _recovery.Pending is null;
        _reload.Enabled = ready && _document is not null;
        _retry.Visible = HasOwnPending;
        _retry.Enabled = ready && HasOwnPending && _retryChecked;
        _close.Enabled = !_busy;
        _debts.Visible = _debtActions.Visible = IsDebt;
        _loadDebts.Visible = _fifo.Visible = IsDraft;
        _unallocated.Visible = IsDraft;
        _status.Text = _document is null ? "Nháp chưa lưu" : PurchaseUi.Status(_document.Status) + (_dirty ? " · Chưa lưu thay đổi" : "");
    }

    private void ConfigureGrid()
    {
        ReturnUi.Column(_debts, "PaymentDebtId", "Khoản nợ", 82);
        ReturnUi.Column(_debts, "PaymentIssueDate", "Ngày phát sinh", 100);
        ReturnUi.Column(_debts, "PaymentDebtSource", "Nguồn", 130);
        ReturnUi.Column(_debts, "PaymentOutstanding", "Dư hiện tại (đ)", 116, numeric: true);
        ReturnUi.Column(_debts, AllocatedColumn, "Phân bổ (đ)", 120, numeric: true);
        ReturnUi.Column(_debts, "PaymentRemaining", "Dư dự kiến (đ)", 120, numeric: true);
        _debts.Columns[AllocatedColumn]!.ReadOnly = false;
        _debts.Columns[AllocatedColumn]!.DefaultCellStyle.BackColor = Color.FromArgb(238, 247, 255);
        _debts.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _debts.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        _debts.ShowCellToolTips = true;
        _debts.CellValidating += (sender, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != _debts.Columns[AllocatedColumn]!.Index || _debts.ReadOnly) return;
            var text = Convert.ToString(e.FormattedValue);
            e.Cancel = !string.IsNullOrWhiteSpace(text) && !TryMoney(text, out _);
            _debts.Rows[e.RowIndex].ErrorText = e.Cancel ? "Nhập tiền VND nguyên đồng không âm." : "";
        };
        _debts.CellValueChanged += (_, e) =>
        {
            if (_applying || e.RowIndex < 0 || e.ColumnIndex != _debts.Columns[AllocatedColumn]!.Index) return;
            MarkEdited();
            UpdateAmounts();
        };
        _debts.CellEndEdit += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != _debts.Columns[AllocatedColumn]!.Index) return;
            var cell = _debts.Rows[e.RowIndex].Cells[AllocatedColumn];
            if (TryMoney(Convert.ToString(cell.Value), out var value)) cell.Value = PurchaseUi.Amount(value);
        };
    }

    private void MarkEdited()
    {
        if (_applying || !CanEdit) return;
        _dirty = true;
        UpdateActions();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F2 when !_debts.ContainsFocus && _partner.Enabled && _partner.CanFocus:
                _partner.Focus();
                _partner.DroppedDown = true;
                return true;
            case Keys.Control | Keys.S:
                if (_save.Enabled) _ = SaveAsync();
                return true;
            case Keys.Control | Keys.Enter:
                if (_post.Enabled && !_debts.IsCurrentCellInEditMode) _ = PostAsync();
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private void CloseAfterCancellation()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(() => { if (!IsDisposed) Close(); }); }
        catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed) { }
    }

    private void FitLabels() => _notice.MaximumSize = new Size(Math.Max(150, ClientSize.Width - 35), 0);

    private bool Ask(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void ApplyToolTips()
    {
        _tip.SetToolTip(_partner, _partner.Text);
        _tip.SetToolTip(_cash, _cash.Text);
        _tip.SetToolTip(_note, _note.Text);
    }

    private static void ConfigureChoice(ComboBox box)
    {
        box.DisplayMember = nameof(PurchaseChoice.Caption);
        box.ValueMember = nameof(PurchaseChoice.Id);
        box.AutoCompleteSource = AutoCompleteSource.ListItems;
        box.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
    }

    private static Label NamedLabel(string name) => new() { Name = name, AutoSize = true, Anchor = AnchorStyles.Left };
    private static ComboBox Choice(string name, string caption, int width) => new()
    { Name = name, AccessibleName = caption, Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
    private static TextBox Entry(string name, string caption, int width, int maxLength) => new()
    { Name = name, AccessibleName = caption, PlaceholderText = caption, Width = width, MaxLength = maxLength };

    private static bool TryMoney(string? input, out decimal value)
    {
        var text = input?.Trim() ?? "";
        if (decimal.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)) return value <= MaxVnd;
        return decimal.TryParse(text, NumberStyles.AllowThousands, PurchaseUi.Vietnamese, out value)
            && value <= MaxVnd && PurchaseUi.Amount(value) == text;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _closeOnCancellation.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
            _tip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record PurposeChoice(short Value, string Caption);
}
