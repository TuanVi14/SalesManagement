using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Imports;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Import;

internal sealed class CatalogImportPage : BatchPage
{
    private const string Route = "imports";
    private sealed record ImportKind(string Key, string Caption);
    private static readonly ImportKind[] Types =
    [
        new("units", "Đơn vị tính"), new("product-groups", "Nhóm hàng"), new("products", "Hàng hóa"),
        new("product-units", "Đơn vị quy đổi và barcode"), new("partner-groups", "Nhóm đối tác"),
        new("partners", "Khách hàng và nhà cung cấp"), new("warehouses", "Kho hàng"), new("cash-accounts", "Danh mục quỹ")
    ];

    private readonly SessionManager _session;
    private readonly BatchPreview _preview = new();
    private readonly ComboBox _kind = new()
    {
        Name = "ImportKind", AccessibleName = "Loại dữ liệu", DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 230, DisplayMember = nameof(ImportKind.Caption), DataSource = Types
    };
    private readonly Label _fileLabel = new() { Name = "ImportSource", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Button _template = Command("ImportTemplate", "Tải &mẫu CSV");
    private readonly Button _choose = Command("ImportChooseFile", "Chọn &tệp");
    private readonly Button _review = Command("ImportPreview", "&Xem trước");
    private readonly Button _history = Command("ImportHistory", "&Lịch sử lô");
    private readonly Button _status = Command("ImportCheckBatch", "&Tra cứu lô");
    private readonly Button _commit = Command("ImportCommit", "Xác nhận &nhập");
    private readonly Button _export = Command("ImportExportErrors", "Xuất &lỗi");
    private string? _file;
    private ImportResult? _batch;
    private bool _awaitingStatus;

    internal CatalogImportPage(SessionManager session, Func<SessionExpiredException, Task> expire) : base(expire)
    {
        _session = session;
        Name = "CatalogImportPage";
        Actions.Controls.AddRange([Caption("Loại dữ liệu"), _kind, _template, _choose, _review, _history, _status, _commit, _export, _fileLabel]);
        var note = new Label
        {
            Text = "Dùng tiêu đề cột của mẫu. Với Excel, định dạng cột mã và barcode là Văn bản để giữ số 0 đầu.",
            Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4, 5, 0, 5)
        };
        Body.Controls.Add(_preview);
        Body.Controls.Add(note);
        _kind.SelectionChangeCommitted += (_, _) => ResetPreview();
        _choose.Click += (_, _) => ChooseFile();
        _template.Click += async (_, _) => await SaveTemplateAsync();
        _review.Click += async (_, _) => await PreviewAsync();
        _history.Click += async (_, _) => await HistoryAsync();
        _status.Click += async (_, _) => await RunAsync(ct => ReadBatchAsync(_batch!.Id, ct));
        _commit.Click += async (_, _) => await CommitAsync();
        _export.Click += async (_, _) => await SaveErrorsAsync();
        _fileLabel.Text = "Chưa chọn tệp.";
        UpdateActions();
    }

    protected override void UpdateActions()
    {
        _kind.Enabled = _choose.Enabled = !Busy && !_awaitingStatus;
        _template.Enabled = _history.Enabled = Connected && !Busy;
        _review.Enabled = Connected && !Busy && !_awaitingStatus && _file is not null;
        _status.Enabled = Connected && !Busy && _batch is not null;
        _commit.Enabled = Connected && !Busy && !_awaitingStatus &&
            _batch is { Status: "preview", ErrorRows: 0, ValidRows: > 0 };
        _export.Enabled = !Busy && _preview.HasErrors;
    }

    private ImportKind SelectedKind => (ImportKind)_kind.SelectedItem!;

    private void ChooseFile()
    {
        if (UploadFile.Choose(this, "Chọn tệp nhập danh mục") is not { } file) return;
        _file = file;
        _fileLabel.Text = Path.GetFileName(_file);
        ResetPreview();
    }

    private Task SaveTemplateAsync()
    {
        var kind = SelectedKind.Key;
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV UTF-8 (*.csv)|*.csv", FileName = $"salesmanagement-{kind}-v1.csv", Title = "Lưu mẫu nhập"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return Task.CompletedTask;
        var path = dialog.FileName;
        return RunAsync(async ct =>
        {
            var file = await _session.SendCatalogAsync<byte[]>(HttpMethod.Get, $"{Route}/templates/{kind}", null, ct)
                ?? throw new InvalidDataException("Missing import template.");
            await File.WriteAllBytesAsync(path, file, ct);
            ShowStatus("Đã lưu mẫu CSV.");
        });
    }

    private Task SaveErrorsAsync()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV UTF-8 (*.csv)|*.csv", FileName = "loi-nhap-danh-muc.csv", Title = "Lưu danh sách lỗi"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return Task.CompletedTask;
        var path = dialog.FileName;
        return RunAsync(async ct =>
        {
            await _preview.SaveErrorsAsync(path, ct);
            ShowStatus("Đã lưu số dòng, cột và lỗi.");
        });
    }

    private Task PreviewAsync() => RunAsync(async ct =>
    {
        var filePath = _file!;
        _batch = null;
        _preview.ShowRows("", []);
        using var data = UploadFile.Open(filePath, ("kind", SelectedKind.Key));
        if (data is null)
        {
            ShowStatus("Chọn tệp CSV UTF-8 hoặc XLSX dung lượng từ 1 byte đến 5 MiB.");
            return;
        }
        var batch = await _session.SendCatalogAsync<ImportResult>(HttpMethod.Post, Route, data, ct,
            timeoutOverride: TimeSpan.FromSeconds(90)) ?? throw new InvalidDataException("Missing import preview.");
        ct.ThrowIfCancellationRequested();
        ApplyBatch(batch);
    });

    private async Task CommitAsync()
    {
        if (!Connected || _awaitingStatus || _batch is not { Status: "preview", ErrorRows: 0, ValidRows: > 0 } batch
            || !Confirm(this, $"Nhập lô #{batch.Id} với {batch.CreateRows:N0} dòng dự kiến tạo mới?", "Xác nhận nhập danh mục"))
            return;
        await RunAsync(async ct =>
        {
            var committed = await _session.SendCatalogAsync<ImportResult>(HttpMethod.Post, $"{Route}/{batch.Id}/commit",
                new ImportCommitRequest(batch.RowVersion), ct, IdempotencyKey(batch.Id, 1), TimeSpan.FromSeconds(90))
                ?? throw new InvalidDataException("Missing import commit result.");
            ct.ThrowIfCancellationRequested();
            ApplyBatch(committed);
        }, () => _awaitingStatus = true);
    }

    private Task HistoryAsync() => RunAsync(async ct =>
    {
        using var history = new BatchHistoryDialog(LoadHistoryAsync, ct);
        if (history.ShowDialog(this) == DialogResult.OK) await ReadBatchAsync(history.BatchId, ct);
        else if (history.Expired is { } expired) await ExpireAsync(expired);
        else ShowStatus("Đã đóng lịch sử lô.");
    });

    private async Task<HistoryPage> LoadHistoryAsync(int page, int size, CancellationToken ct)
    {
        var history = await _session.SendCatalogAsync<PagedResult<ImportResult>>(HttpMethod.Get,
            $"{Route}?page={page}&pageSize={size}", null, ct) ?? throw new InvalidDataException("Missing import history.");
        return new(history.Items.Select(item => new HistoryRow(item.Id, KindName(item.Kind), "", StatusName(item.Status))).ToArray(),
            history.TotalCount);
    }

    private async Task ReadBatchAsync(long id, CancellationToken ct)
    {
        var batch = await _session.SendCatalogAsync<ImportResult>(HttpMethod.Get, $"{Route}/{id}", null, ct,
            timeoutOverride: TimeSpan.FromSeconds(90))
            ?? throw new InvalidDataException("Missing import batch.");
        ct.ThrowIfCancellationRequested();
        _awaitingStatus = false;
        ApplyBatch(batch);
    }

    private void ApplyBatch(ImportResult batch)
    {
        _batch = batch;
        var kind = KindName(batch.Kind);
        _preview.ShowRows($"Lô #{batch.Id} · {kind} · {StatusName(batch.Status)}\r\n"
            + $"{batch.TotalRows:N0} dòng · {batch.ValidRows:N0} hợp lệ · {batch.ErrorRows:N0} lỗi · {batch.DuplicateRows:N0} trùng · "
            + $"{batch.CreateRows:N0} tạo mới · {batch.UpdateRows:N0} cập nhật",
            batch.Rows.Select(row => new BatchPreviewRow(row.RowNo, kind, Format(row.Original), Format(row.Normalized),
                row.Errors.Select(issue => new BatchIssue(issue.Field, BatchErrors.Translate(issue.Code))).ToArray())).ToArray());
        ShowStatus(batch.Status == "committed" ? $"Lô #{batch.Id} đã nhập thành công."
            : batch.ErrorRows > 0 ? "Kiểm tra lỗi theo dòng, sửa tệp và xem trước lại." : "Kiểm tra bản xem trước trước khi xác nhận nhập.");
    }

    private void ResetPreview()
    {
        _batch = null;
        _preview.ShowRows("", []);
        ShowStatus(_file is null ? "Chọn mẫu và tệp để bắt đầu." : "Dùng nút Xem trước để kiểm tra các dòng trong tệp.");
        UpdateActions();
    }

    private static string Format(IReadOnlyDictionary<string, string> values) =>
        string.Join(" · ", values.Select(item => $"{item.Key}: {item.Value}"));

    private static string KindName(string kind) => Types.FirstOrDefault(item => item.Key == kind)?.Caption ?? kind;

    private static string StatusName(string status) => status switch
    {
        "committed" => "Đã nhập", "preview" => "Xem trước", "failed" => "Có lỗi", _ => "Chưa xác định"
    };
}
