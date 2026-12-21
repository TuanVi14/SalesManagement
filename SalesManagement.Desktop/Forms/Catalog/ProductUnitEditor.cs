using SalesManagement.Contracts.Catalog;

namespace SalesManagement.Desktop.Forms.Catalog;

internal sealed class ProductUnitEditor : UserControl
{
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AccessibleName = "Các đơn vị quy đổi",
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
        BackgroundColor = Color.White, AllowUserToAddRows = false, AllowUserToDeleteRows = false
    };
    private readonly FlowLayoutPanel _actions = new() { Dock = DockStyle.Bottom, AutoSize = true };
    private readonly Dictionary<DataGridViewRow, object?> _originalFactors = [];

    internal ProductUnitEditor(IEnumerable<CatalogItem> catalog, IEnumerable<ProductUnitRequest> current)
    {
        Height = 175;
        MinimumSize = new Size(0, 148);
        var existing = current.ToArray();
        var existingIds = existing.Select(unit => unit.UnitId).ToHashSet();
        var units = CatalogPages.UnitChoices(catalog.Where(unit => unit.IsActive || existingIds.Contains(unit.Id))).ToArray();
        _grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            HeaderText = "Đơn vị", FillWeight = 40, DataSource = units,
            DisplayMember = nameof(CatalogChoice<long>.Caption), ValueMember = nameof(CatalogChoice<long>.Value)
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hệ số", FillWeight = 18, MaxInputLength = 22 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Barcode", FillWeight = 28, MaxInputLength = 100 });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Sử dụng", FillWeight = 17 });
        foreach (var unit in existing)
        {
            var row = _grid.Rows[_grid.Rows.Add(unit.UnitId, CatalogPages.Number(unit.FactorToBase), unit.Barcode ?? "", unit.IsActive)];
            row.Tag = unit.UnitId;
            row.Cells[0].ReadOnly = true;
        }

        var add = new Button { Text = "Thêm &dòng", AutoSize = true, Enabled = units.Length > 0 };
        var remove = new Button { Text = "&Bỏ dòng mới", AutoSize = true, Enabled = false };
        _grid.SelectionChanged += (_, _) => remove.Enabled = _grid.CurrentRow is { Tag: null };
        add.Click += (_, _) =>
        {
            var row = _grid.Rows[_grid.Rows.Add()];
            row.Cells[1].Value = "1";
            row.Cells[3].Value = true;
            _grid.CurrentCell = row.Cells[0];
            _grid.Focus();
            _grid.BeginEdit(selectAll: true);
        };
        remove.Click += (_, _) =>
        {
            if (_grid.CurrentRow is { Tag: null } row) _grid.Rows.Remove(row);
        };
        _actions.Controls.AddRange([add, remove]);
        Controls.Add(_grid);
        Controls.Add(_actions);
    }

    internal void SetReadOnly()
    {
        _grid.ReadOnly = true;
        _actions.Visible = false;
    }

    internal List<ProductUnitRequest>? Read(long baseId, string? baseBarcode, Action<string> error)
    {
        if (!_grid.EndEdit())
        {
            error("Hoàn tất chỉnh sửa đơn vị quy đổi.");
            return null;
        }

        var units = new HashSet<long> { baseId };
        var barcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (baseBarcode is not null) barcodes.Add(baseBarcode);
        var result = new List<ProductUnitRequest> { new(baseId, 1m, baseBarcode, true) };
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is long existingId && existingId == baseId) continue;
            row.ErrorText = "";
            var barcode = (row.Cells[2].Value as string)?.Trim();
            if (barcode == "") barcode = null;
            if (row.Cells[0].Value is not long id || !units.Add(id))
                row.ErrorText = "Chọn đơn vị khác đơn vị cơ sở và các đơn vị đã chọn.";
            else if (!CatalogPages.TryAmount(row.Cells[1].Value as string, out var factor) || factor == 0)
                row.ErrorText = "Hệ số phải lớn hơn 0 và có tối đa 6 chữ số thập phân.";
            else if (barcode is not null && !barcodes.Add(barcode))
                row.ErrorText = "Barcode trùng trong hàng hóa.";
            else
                result.Add(new ProductUnitRequest(id, factor, barcode, row.Cells[3].Value is true));

            if (row.ErrorText.Length > 0)
            {
                _grid.CurrentCell = row.Cells[0];
                error(row.ErrorText);
                return null;
            }
        }

        return result;
    }

    internal string? SetBase(long previous, string? previousBarcode, long current)
    {
        _grid.EndEdit();
        _grid.CurrentCell = null;
        string? barcode = null;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not long unitId) continue;
            if (unitId == previous) row.Cells[2].Value = previousBarcode;
            row.Visible = unitId != current;
            if (unitId == current) barcode = row.Cells[2].Value as string;
        }
        return barcode;
    }

    internal void ResetFactors(bool leavingOriginal, bool returningToOriginal)
    {
        if (leavingOriginal)
        {
            _originalFactors.Clear();
            foreach (DataGridViewRow row in _grid.Rows) _originalFactors.Add(row, row.Cells[1].Value);
        }

        foreach (DataGridViewRow row in _grid.Rows)
        {
            row.Cells[1].Value = returningToOriginal ? _originalFactors.GetValueOrDefault(row) : null;
        }
    }
}
