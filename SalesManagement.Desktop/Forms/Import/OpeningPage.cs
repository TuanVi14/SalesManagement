using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Opening;
using System.Globalization;
using System.Security.Cryptography;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Import;

internal sealed class OpeningPage : BatchPage
{
    private const string Route = "opening-batches";
    private readonly SessionManager _session;
    private readonly OpeningInput _input = new();
    private readonly BatchPreview _preview = new();
    private readonly BatchPreview _reconciliation = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Name = "OpeningTabs" };
    private readonly Button _load = Command("OpeningLookups", "Tải &danh mục");
    private readonly Button _review = Command("OpeningPreview", "&Xem trước");
    private readonly Button _template = Command("OpeningTemplate", "Tải &mẫu CSV");
    private readonly Button _file = Command("OpeningChooseFile", "Xem trước &tệp");
    private readonly Button _history = Command("OpeningHistory", "&Lịch sử lô");
    private readonly Button _status = Command("OpeningCheckBatch", "&Tra cứu lô");
    private readonly Button _post = Command("OpeningPost", "&Ghi sổ");
    private readonly Button _reconcile = Command("OpeningReconcile", "Đối &chiếu");
    private OpeningBatchResponse? _batch;
    private bool _awaitingStatus;
    private bool _fromInput;
    private OpeningPreviewRequest? _lastReview;
    private Guid _reviewKey;
    private (DateOnly Date, string Note, string Digest)? _lastFileReview;
    private Guid _fileReviewKey;

    internal OpeningPage(SessionManager session, Func<SessionExpiredException, Task> expire) : base(expire)
    {
        _session = session;
        Name = "OpeningPage";
        Actions.Controls.AddRange([_load, _review, _template, _file, _history, _status, _post, _reconcile]);
        AddTab("Dữ liệu đầu kỳ", _input);
        AddTab("Xem trước và kết quả", _preview);
        AddTab("Đối chiếu sổ", _reconciliation);
        Body.Controls.Add(_tabs);
        _load.Click += async (_, _) => await LoadLookupsAsync();
        _review.Click += async (_, _) => await ReviewAsync();
        _template.Click += async (_, _) => await SaveTemplateAsync();
        _file.Click += async (_, _) => await ReviewFileAsync();
        _history.Click += async (_, _) => await OpenHistoryAsync();
        _status.Click += async (_, _) => await RunAsync(ct => ReadBatchAsync(_batch!.Id, ct));
        _post.Click += async (_, _) => await PostAsync();
        _reconcile.Click += async (_, _) => await ReconcileAsync();
        _input.InputChanged += () =>
        {
            if (!_fromInput || _batch?.Status != 0 || _awaitingStatus) return;
            _batch = null;
            _lastReview = null;
            _preview.ShowRows("Dữ liệu nhập đã thay đổi. Xem trước lại trước khi ghi sổ.", []);
            UpdateActions();
        };
        VisibleChanged += async (_, _) =>
        {
            if (Visible && Connected && !_input.Loaded) await LoadLookupsAsync();
        };
        ShowStatus("Tải danh mục để nhập các dòng đầu kỳ, hoặc mở lô có sẵn từ lịch sử.");
        UpdateActions();
    }

    protected override void UpdateActions()
    {
        _load.Enabled = Connected && !Busy && !_input.Loaded;
        _review.Enabled = Connected && !Busy && _input.Loaded && !_awaitingStatus;
        _template.Enabled = Connected && !Busy;
        _file.Enabled = Connected && !Busy && !_awaitingStatus;
        _history.Enabled = Connected && !Busy;
        _status.Enabled = Connected && !Busy && _batch is not null;
        _post.Enabled = Connected && !Busy && !_awaitingStatus && _batch?.Status == 0;
        _reconcile.Enabled = Connected && !Busy && _batch?.Status == 1;
        _input.Enabled = !Busy && !_awaitingStatus;
    }

    private Task LoadLookupsAsync() => RunAsync(async ct =>
    {
        await _input.LoadAsync(_session, ct);
        ShowStatus("Danh mục đã sẵn sàng. Có thể nhập cùng lô trên các tab tồn kho, phải thu, phải trả và quỹ.");
    });

    private Task ReviewAsync() => RunAsync(async ct =>
    {
        var input = _input.Read(out var error);
        if (input is null)
        {
            ShowStatus(error!);
            _tabs.SelectedIndex = 0;
            return;
        }
        _batch = null;
        _fromInput = true;
        _preview.ShowRows("", []);
        if (_lastReview is null || _lastReview.BusinessDate != input.BusinessDate ||
            _lastReview.Note != input.Note || !_lastReview.Lines.SequenceEqual(input.Lines))
        {
            _lastReview = input;
            _reviewKey = Guid.NewGuid();
        }
        var review = await _session.SendCatalogAsync<OpeningPreviewResponse>(HttpMethod.Post, Route, input, ct,
            _reviewKey, TimeSpan.FromSeconds(90)) ?? throw new InvalidDataException("Missing opening preview.");
        ct.ThrowIfCancellationRequested();
        ApplyPreview(review);
    });

    private Task SaveTemplateAsync()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV UTF-8 (*.csv)|*.csv", FileName = "salesmanagement-opening-v1.csv", Title = "Lưu mẫu đầu kỳ"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return Task.CompletedTask;
        var path = dialog.FileName;
        return RunAsync(async ct =>
        {
            var file = await _session.SendCatalogAsync<byte[]>(HttpMethod.Get, "imports/templates/opening", null, ct)
                ?? throw new InvalidDataException("Missing opening template.");
            await File.WriteAllBytesAsync(path, file, ct);
            ShowStatus("Đã lưu mẫu CSV đầu kỳ.");
        });
    }

    private Task ReviewFileAsync()
    {
        var date = _input.BusinessDate;
        var note = _input.Note ?? "";
        if (UploadFile.Choose(this, $"Xem trước tệp đầu kỳ ngày {date:dd/MM/yyyy}") is not { } path)
            return Task.CompletedTask;
        return RunAsync(async ct =>
        {
            _batch = null;
            _fromInput = true;
            _preview.ShowRows("", []);
            using var data = UploadFile.Open(path, out var file, ("businessDate", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("note", note));
            if (data is null || file is null)
            {
                ShowStatus("Chọn tệp CSV UTF-8 hoặc XLSX dung lượng từ 1 byte đến 5 MiB.");
                return;
            }
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
            file.Position = 0;
            var fingerprint = (date, note, digest);
            if (_lastFileReview != fingerprint)
            {
                _lastFileReview = fingerprint;
                _fileReviewKey = Guid.NewGuid();
            }
            var review = await _session.SendCatalogAsync<OpeningPreviewResponse>(HttpMethod.Post, $"{Route}/file", data, ct,
                _fileReviewKey, TimeSpan.FromSeconds(90)) ?? throw new InvalidDataException("Missing opening file preview.");
            ct.ThrowIfCancellationRequested();
            _lastFileReview = null;
            ApplyPreview(review);
        });
    }

    private void ApplyPreview(OpeningPreviewResponse review)
    {
        _batch = review.Batch;
        _lastReview = null;
        _preview.ShowRows(Summary(review.Batch, review.Totals), review.Lines.Select(ToReviewRow).ToArray());
        _reconciliation.ShowRows("", []);
        _tabs.SelectedIndex = 1;
        ShowStatus(review.Batch is null ? "Kiểm tra lỗi theo dòng và sửa dữ liệu." : "Bản xem trước đã sẵn sàng. Kiểm tra số liệu trước khi ghi sổ.");
    }

    private async Task PostAsync()
    {
        var batch = _batch;
        if (!Connected || _awaitingStatus || batch?.Status != 0 ||
            !Confirm(this, $"Ghi sổ lô đầu kỳ #{batch.Id}, ngày {batch.BusinessDate:dd/MM/yyyy}?", "Xác nhận ghi sổ"))
            return;

        await RunAsync(async ct =>
        {
            var posted = await _session.SendCatalogAsync<OpeningBatchResponse>(HttpMethod.Post,
                $"{Route}/{batch.Id}/post", new OpeningPostRequest(batch.RowVersion), ct,
                IdempotencyKey(batch.Id, 2), TimeSpan.FromSeconds(90))
                ?? throw new InvalidDataException("Missing opening post result.");
            ct.ThrowIfCancellationRequested();
            ApplyBatch(posted);
        }, () => _awaitingStatus = true);
        if (!IsDisposed && _batch?.Status == 1) await ReconcileAsync();
    }

    private Task OpenHistoryAsync() => RunAsync(async ct =>
    {
        using var history = new BatchHistoryDialog(LoadHistoryAsync, ct);
        if (history.ShowDialog(this) == DialogResult.OK) await ReadBatchAsync(history.BatchId, ct);
        else if (history.Expired is { } expired) throw expired;
        else ShowStatus("Đã đóng lịch sử lô.");
    });

    private async Task<HistoryPage> LoadHistoryAsync(int page, int size, CancellationToken ct)
    {
        var history = await _session.SendCatalogAsync<PagedResult<OpeningBatchResponse>>(HttpMethod.Get,
            $"{Route}?page={page}&pageSize={size}", null, ct) ?? throw new InvalidDataException("Missing opening history.");
        return new(history.Items.Select(item => new HistoryRow(item.Id, item.BusinessDate.ToString("dd/MM/yyyy"),
            item.Number ?? item.Note ?? "", StatusName(item.Status))).ToArray(), history.TotalCount);
    }

    private async Task ReadBatchAsync(long id, CancellationToken ct)
    {
        var batch = await _session.SendCatalogAsync<OpeningBatchResponse>(HttpMethod.Get, $"{Route}/{id}", null, ct)
            ?? throw new InvalidDataException("Missing opening batch.");
        ct.ThrowIfCancellationRequested();
        _awaitingStatus = false;
        ApplyBatch(batch);
    }

    private void ApplyBatch(OpeningBatchResponse batch)
    {
        _batch = batch;
        _fromInput = false;
        var rows = batch.PreviewLines?.Select(ToReviewRow).ToArray()
            ?? batch.Lines.Select((line, index) =>
            {
                var original = batch.ReviewedLines is { } saved && index < saved.Count ? saved[index] : null;
                return new BatchPreviewRow(index + 1, OpeningInput.KindName(line.Kind), Original(original), Normalized(line), []);
            }).ToArray();
        _preview.ShowRows(Summary(batch, batch.Totals), rows);
        _reconciliation.ShowRows("", []);
        _tabs.SelectedIndex = 1;
        ShowStatus($"Lô #{batch.Id} · {StatusName(batch.Status)}");
    }

    private Task ReconcileAsync() => RunAsync(async ct =>
    {
        if (_batch?.Status != 1) return;
        var data = await _session.SendCatalogAsync<OpeningReconciliationResponse>(HttpMethod.Get,
            $"{Route}/{_batch.Id}/reconciliation", null, ct, timeoutOverride: TimeSpan.FromSeconds(90))
            ?? throw new InvalidDataException("Missing opening reconciliation.");
        ct.ThrowIfCancellationRequested();
        _reconciliation.ShowRows(data.Matches ? "Sổ và số dư khớp." : "Phát hiện chênh lệch giữa sổ và số dư.",
            data.Lines.Select((line, index) => new BatchPreviewRow(index + 1, OpeningInput.KindName(line.Expected.Kind),
                Normalized(line.Expected), $"Đầu kỳ: {Amount(line.OpeningLedgerQuantity)} / {Amount(line.OpeningLedgerValue)} đ"
                + $" · Sổ: {Amount(line.LedgerQuantity)} / {Amount(line.LedgerValue)} đ"
                + $" · Số dư: {Amount(line.ProjectionQuantity)} / {Amount(line.ProjectionValue)} đ",
                line.Matches ? [] : [new BatchIssue("Đối chiếu", "Sổ và số dư chênh lệch.")])).ToArray());
        _tabs.SelectedIndex = 2;
        ShowStatus(data.Matches ? $"Lô #{data.BatchId} · Đã đối chiếu" : $"Lô #{data.BatchId} · Có chênh lệch");
    });

    private BatchPreviewRow ToReviewRow(OpeningPreviewLine line)
    {
        var normalized = line.Normalized is null ? "" : Normalized(line.Normalized);
        if (line.FactorToBase is { } factor) normalized += $" · Hệ số {Amount(factor)}";
        return new(line.RowNumber, OpeningInput.KindName(line.Original?.Kind ?? line.Normalized?.Kind ?? 0),
            line.OriginalFields is { } fields ? string.Join(" · ", fields.Select(field => $"{field.Key}: {field.Value}"))
                : Original(line.Original),
            normalized, line.Errors.Select(error => new BatchIssue(error.Field, BatchErrors.Translate(error.Code))).ToArray());
    }

    private string Original(OpeningLineRequest? line) => line is null ? "" : Details(
        line.ProductId, line.WarehouseId, line.PartnerId, line.CashAccountId, line.QuantityEntered, line.ValueVnd,
        line.DueDate, line.SourceRef, line.UnitId is { } unit ? _input.NameOf("ĐVT", unit) : null);

    private string Normalized(OpeningLineResponse line) => Details(
        line.ProductId, line.WarehouseId, line.PartnerId, line.CashAccountId, line.QuantityBase, line.ValueVnd,
        line.DueDate, line.SourceRef, line.QuantityBase is null ? null : "Theo ĐVT cơ sở");

    private string Details(long? product, long? warehouse, long? partner, long? cash, decimal? quantity,
        decimal value, DateOnly? due, string? source, string? unit) =>
        string.Join(" · ", new[]
        {
            product is { } p ? _input.NameOf("Hàng", p) : null, warehouse is { } w ? _input.NameOf("Kho", w) : null,
            partner is { } person ? _input.NameOf("Đối tác", person) : null, cash is { } c ? _input.NameOf("Quỹ", c) : null,
            quantity is { } q ? $"SL {Amount(q)}" : null, unit, $"{Amount(value)} đ",
            due is { } date ? $"Hạn {date:dd/MM/yyyy}" : null,
            source is not null ? $"Nguồn {source}" : null
        }.Where(text => text is not null));

    private static string Summary(OpeningBatchResponse? batch, OpeningTotals totals)
    {
        var title = batch is null ? "Xem trước" : $"Lô #{batch.Id} · {batch.BusinessDate:dd/MM/yyyy} · {StatusName(batch.Status)}";
        return $"{title} · {totals.LineCount:N0} dòng · {totals.ValidCount:N0} hợp lệ · {totals.ErrorCount:N0} lỗi\r\n"
            + $"SL cơ sở {Amount(totals.StockQuantityBase)} · Tồn {Amount(totals.StockValueVnd)} đ · Phải thu {Amount(totals.ReceivableVnd)} đ"
            + $" · Phải trả {Amount(totals.PayableVnd)} đ · Quỹ {Amount(totals.CashVnd)} đ";
    }

    private static string StatusName(short status) => status switch
    {
        0 => "Nháp", 1 => "Đã ghi sổ", 2 => "Đã hủy", _ => "Chưa xác định"
    };

    private void AddTab(string caption, Control contents)
    {
        var tab = new TabPage(caption);
        tab.Controls.Add(contents);
        _tabs.TabPages.Add(tab);
    }
}
