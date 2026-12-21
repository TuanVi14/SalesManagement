using System.Text;

namespace SalesManagement.Desktop.Forms.Import;

internal sealed record BatchIssue(string Field, string Message);
internal sealed record BatchPreviewRow(int Number, string Kind, string Original, string Normalized, IReadOnlyList<BatchIssue> Issues);

internal sealed class BatchPreview : UserControl
{
    private readonly Label _summary = new() { Name = "BatchSummary", AutoSize = true, Padding = new Padding(2, 5, 5, 5) };
    private readonly CheckBox _errorsOnly = new() { Name = "BatchErrorsOnly", Text = "Chỉ hiện dòng &lỗi", AutoSize = true };
    private readonly DataGridView _grid = new()
    {
        Name = "BatchPreviewGrid", AccessibleName = "Kết quả xem trước theo dòng", Dock = DockStyle.Fill,
        ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, VirtualMode = true,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, BackgroundColor = Color.White
    };
    private IReadOnlyList<BatchPreviewRow> _all = [];
    private IReadOnlyList<BatchPreviewRow> _visibleRows = [];

    internal BatchPreview()
    {
        Dock = DockStyle.Fill;
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown };
        top.Controls.AddRange([_summary, _errorsOnly]);
        foreach (var (heading, width) in new[] { ("Dòng", 35), ("Loại", 70), ("Giá trị gốc", 170),
            ("Giá trị chuẩn hóa", 170), ("Lỗi theo cột", 140) })
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = heading, FillWeight = width, SortMode = DataGridViewColumnSortMode.NotSortable });
        }
        var selection = new TextBox
        {
            Name = "BatchRowDetail", AccessibleName = "Chi tiết dòng đang chọn", Dock = DockStyle.Bottom,
            Height = 88, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical
        };
        _grid.CellValueNeeded += (_, e) =>
        {
            var row = _visibleRows[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => row.Number, 1 => row.Kind, 2 => row.Original,
                3 => row.Normalized, _ => string.Join("; ", row.Issues.Select(issue => $"{issue.Field} — {issue.Message}"))
            };
        };
        _grid.SelectionChanged += (_, _) =>
        {
            if (_grid.CurrentRow?.Index is int index && index >= 0 && index < _visibleRows.Count)
            {
                var row = _visibleRows[index];
                selection.Text = $"Dòng {row.Number} · {row.Kind}\r\nGiá trị gốc: {row.Original}\r\n"
                    + $"Chuẩn hóa: {row.Normalized}\r\n"
                    + string.Join("\r\n", row.Issues.Select(issue => $"{issue.Field} — {issue.Message}"));
            }
            else selection.Clear();
        };
        _errorsOnly.CheckedChanged += (_, _) => RefreshRows();
        Controls.Add(_grid);
        Controls.Add(selection);
        Controls.Add(top);
    }

    internal bool HasErrors => _all.Any(row => row.Issues.Count > 0);

    internal void ShowRows(string summary, IReadOnlyList<BatchPreviewRow> rows)
    {
        _all = rows;
        _summary.Text = summary;
        _errorsOnly.Enabled = HasErrors;
        if (!_errorsOnly.Enabled) _errorsOnly.Checked = false;
        RefreshRows();
    }

    internal Task SaveErrorsAsync(string path, CancellationToken ct)
    {
        var csv = new StringBuilder("Dòng,Cột,Lỗi\r\n");
        foreach (var row in _all)
        {
            foreach (var issue in row.Issues)
            {
                ct.ThrowIfCancellationRequested();
                csv.Append(row.Number).Append(',').Append(Escape(issue.Field)).Append(',').Append(Escape(issue.Message)).Append("\r\n");
            }
        }
        return File.WriteAllTextAsync(path, csv.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);
    }

    private void RefreshRows()
    {
        _grid.RowCount = 0;
        _visibleRows = _errorsOnly.Checked ? _all.Where(row => row.Issues.Count > 0).ToArray() : _all;
        _grid.RowCount = _visibleRows.Count;
        _grid.Invalidate();
    }

    private static string Escape(string value)
    {
        var trimmed = value.AsSpan().TrimStart();
        if ((!trimmed.IsEmpty && trimmed[0] is '=' or '+' or '-' or '@') || value.StartsWith('\t')
            || value.StartsWith('\r') || value.StartsWith('\n'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
