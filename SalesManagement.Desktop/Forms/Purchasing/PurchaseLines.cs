using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Purchasing;
using SalesManagement.Desktop.Forms.Catalog;

namespace SalesManagement.Desktop.Forms.Purchasing;

internal sealed class PurchaseLines : DataGridView
{
    private IReadOnlyList<PurchaseChoice> _warehouses = [];
    private IReadOnlyDictionary<long, PurchaseChoice> _units = new Dictionary<long, PurchaseChoice>();
    private bool _updating;

    internal PurchaseLines()
    {
        Name = "PurchaseLines";
        AccessibleName = "Các dòng hàng mua";
        Dock = DockStyle.Fill;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        RowHeadersVisible = true;
        BackgroundColor = Color.White;
        MultiSelect = false;
        ShowCellToolTips = true;
        Columns.AddRange(TextColumn("code", "Mã hàng", 70, readOnly: true),
            TextColumn("name", "Tên hàng", 140, readOnly: true), ComboColumn("warehouse", "Kho", 110),
            ComboColumn("unit", "Đơn vị", 80), TextColumn("quantity", "Số lượng", 65),
            TextColumn("baseQuantity", "SL cơ sở", 65, readOnly: true),
            TextColumn("price", "Đơn giá mua", 80), new DataGridViewCheckBoxColumn
            { Name = "promotion", HeaderText = "KM", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable },
            TextColumn("amount", "Tiền hàng", 80, readOnly: true),
            TextColumn("net", "Sau CK", 80, readOnly: true));
        CellValueChanged += (_, e) =>
        {
            if (_updating || e.RowIndex < 0 || e.ColumnIndex < 0 || Columns[e.ColumnIndex].Name is "amount" or "net" or "baseQuantity") return;
            UpdateAmount(Rows[e.RowIndex]);
            LinesChanged?.Invoke();
        };
        CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (!_updating && !ReadOnly && IsCurrentCellDirty && CurrentCell is DataGridViewCheckBoxCell or DataGridViewComboBoxCell)
                CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
    }

    internal event Action? LinesChanged;

    internal void LoadChoices(IReadOnlyList<PurchaseChoice> warehouses, IReadOnlyList<PurchaseChoice> units)
    {
        _warehouses = warehouses;
        _units = units.ToDictionary(unit => unit.Id);
    }

    internal void AddProduct(ProductResponse product, long? firstWarehouse, string? barcode, int? insertAt = null)
    {
        if (RowCount >= 500) return;
        var activeUnits = ActiveUnits(product);
        var scanned = product.Units.FirstOrDefault(unit => unit.IsActive && unit.Barcode is not null &&
            unit.Barcode.Equals(barcode, StringComparison.OrdinalIgnoreCase));
        var preferred = scanned?.UnitId ?? product.BaseUnitId;
        var unitId = activeUnits.Any(unit => unit.Id == preferred) ? (long?)preferred : activeUnits.FirstOrDefault()?.Id;
        var row = AddRow(product.Id, product.Code, product.Name, firstWarehouse, unitId, activeUnits, 1, 0, false, 0, insertAt: insertAt);
        LinesChanged?.Invoke();
        CurrentCell = row.Cells["quantity"];
        Focus();
        BeginEdit(selectAll: true);
    }

    private List<PurchaseChoice> ActiveUnits(ProductResponse product)
    {
        if (!product.IsActive) return [];
        var choices = product.Units.Where(unit => unit.IsActive && _units.ContainsKey(unit.UnitId))
            .Select(unit => _units[unit.UnitId] with { Factor = unit.UnitId == product.BaseUnitId ? 1 : unit.FactorToBase }).ToList();
        if (_units.TryGetValue(product.BaseUnitId, out var baseUnit) && choices.All(unit => unit.Id != baseUnit.Id))
            choices.Insert(0, baseUnit);
        return choices;
    }

    internal void ReplaceCurrent(ProductResponse product, string? barcode)
    {
        if (ReadOnly || CurrentRow is not { } oldRow || !EndEdit()) return;
        var warehouse = oldRow.Cells["warehouse"].Value as long?;
        var index = oldRow.Index;
        var rowCount = RowCount;
        Rows.RemoveAt(index);
        AddProduct(product, warehouse, barcode, index);
        // Replacement is a new product selection (quantity/price reset), not a
        // silent conversion of the old product's price or unit.
        System.Diagnostics.Debug.Assert(RowCount == rowCount);
    }

    internal void Apply(IReadOnlyList<PurchaseLineResponse> lines, IReadOnlyDictionary<long, ProductResponse> products, bool posted)
    {
        _updating = true;
        try
        {
            Rows.Clear();
            foreach (var line in lines)
            {
                var options = !posted && products.TryGetValue(line.ProductId, out var product) ? ActiveUnits(product) : [];
                if (options.All(unit => unit.Id != line.UnitId))
                    options.Add(new PurchaseChoice(line.UnitId, posted ? line.UnitName : line.UnitName + " (ngừng sử dụng)",
                        line.FactorToBase, posted));
                AddRow(line.ProductId, line.ProductCode, line.ProductName, line.WarehouseId, line.UnitId,
                    options, line.Quantity, line.UnitPrice, line.IsPromotion, line.GrossAmount, line.NetAmount);
            }
        }
        finally { _updating = false; }
    }

    internal void RemoveCurrent()
    {
        if (CurrentRow is not { } row) return;
        Rows.Remove(row);
        LinesChanged?.Invoke();
    }

    internal void ClearOfficialLineAmounts()
    {
        foreach (DataGridViewRow row in Rows) row.Cells["net"].Value = null;
    }

    internal bool TryRead(out IReadOnlyList<PurchaseLineRequest> lines, out string? error)
    {
        var result = new List<PurchaseLineRequest>();
        lines = result;
        error = null;
        if (!EndEdit())
        {
            error = "Hoàn tất chỉnh sửa dòng hàng đang chọn.";
            return false;
        }
        foreach (DataGridViewRow row in Rows)
        {
            row.ErrorText = "";
            if (row.Cells["warehouse"].Value is not long warehouse)
                return Reject(row, "warehouse", "Chọn kho nhập.", out error);
            if (row.Cells["unit"].Value is not long unit)
                return Reject(row, "unit", "Chọn đơn vị tính.", out error);
            if (SelectedUnit(row) is not { Available: true })
                return Reject(row, "unit", "Đơn vị hoặc hàng không còn sử dụng. Chọn lại hoặc thay hàng.", out error);
            if (!CatalogPages.TryAmount(row.Cells["quantity"].Value as string, out var quantity) || quantity <= 0)
                return Reject(row, "quantity", "Số lượng phải lớn hơn 0 và có tối đa 6 chữ số thập phân.", out error);
            if (!CatalogPages.TryAmount(row.Cells["price"].Value as string, out var price))
                return Reject(row, "price", "Đơn giá không âm và có tối đa 6 chữ số thập phân.", out error);
            var promotion = row.Cells["promotion"].Value is true;
            if (promotion && price != 0)
                return Reject(row, "price", "Dòng khuyến mại phải có đơn giá bằng 0.", out error);
            result.Add(new PurchaseLineRequest((long)row.Tag!, warehouse, unit, quantity, price, promotion));
        }
        if (result.Count != 0) return true;
        error = "Thêm ít nhất một dòng hàng.";
        return false;
    }

    internal decimal? PreviewSubtotal()
    {
        try
        {
            decimal total = 0;
            foreach (DataGridViewRow row in Rows)
            {
                if (Gross(row) is not { } gross) return null;
                total += gross;
            }
            return total;
        }
        catch (OverflowException) { return null; }
    }

    private DataGridViewRow AddRow(long productId, string code, string name, long? warehouse, long? unit,
        IReadOnlyList<PurchaseChoice> units, decimal quantity, decimal price, bool promotion, decimal amount, decimal? net = null,
        int? insertAt = null)
    {
        var changed = _updating;
        _updating = true;
        try
        {
            DataGridViewRow row;
            if (insertAt is { } index && index < Rows.Count)
            {
                Rows.Insert(index, 1);
                row = Rows[index];
            }
            else row = Rows[Rows.Add()];
            row.Tag = productId;
            var warehouses = warehouse is { } id && _warehouses.All(item => item.Id != id)
                ? [.. _warehouses, new PurchaseChoice(id, $"Kho #{id}")] : _warehouses.ToArray();
            SetChoices(row, "warehouse", warehouses, warehouse);
            SetChoices(row, "unit", units.ToArray(), unit);
            row.Cells["code"].Value = code;
            row.Cells["name"].Value = name;
            row.Cells["name"].ToolTipText = name;
            row.Cells["code"].ToolTipText = code;
            row.Cells["quantity"].Value = PurchaseUi.Entry(quantity);
            row.Cells["price"].Value = PurchaseUi.Entry(price);
            row.Cells["promotion"].Value = promotion;
            row.Cells["amount"].Value = PurchaseUi.Amount(amount);
            if (net is not null) row.Cells["net"].Value = PurchaseUi.Amount(net.Value);
            UpdateBaseQuantity(row);
            return row;
        }
        finally { _updating = changed; }
    }

    private void UpdateAmount(DataGridViewRow row)
    {
        try { row.Cells["amount"].Value = Gross(row) is { } gross ? PurchaseUi.Amount(gross) : "—"; }
        catch (OverflowException) { row.Cells["amount"].Value = "—"; }
        UpdateBaseQuantity(row);
    }

    private static PurchaseChoice? SelectedUnit(DataGridViewRow row) =>
        row.Cells["unit"] is DataGridViewComboBoxCell { Value: long id, DataSource: PurchaseChoice[] choices }
            ? choices.FirstOrDefault(choice => choice.Id == id) : null;

    private static void UpdateBaseQuantity(DataGridViewRow row)
    {
        var cell = row.Cells["baseQuantity"];
        var choice = SelectedUnit(row);
        try
        {
            cell.Value = choice is not null && CatalogPages.TryAmount(row.Cells["quantity"].Value as string, out var quantity)
                ? PurchaseUi.Amount(decimal.Round(quantity * choice.Factor, 6, MidpointRounding.AwayFromZero)) : "—";
            cell.ToolTipText = choice is null ? "" : $"Hệ số quy đổi: {PurchaseUi.Amount(choice.Factor)}";
        }
        catch (OverflowException) { cell.Value = "—"; }
    }

    private static decimal? Gross(DataGridViewRow row) =>
        CatalogPages.TryAmount(row.Cells["quantity"].Value as string, out var q)
            && CatalogPages.TryAmount(row.Cells["price"].Value as string, out var price)
            ? decimal.Round(q * price, 0, MidpointRounding.AwayFromZero) : null;

    private bool Reject(DataGridViewRow row, string column, string message, out string? error)
    {
        error = $"Dòng {row.Index + 1}. {message}";
        row.ErrorText = message;
        CurrentCell = row.Cells[column];
        Focus();
        return false;
    }

    private static void SetChoices(DataGridViewRow row, string name, PurchaseChoice[] options, long? selected)
    {
        var cell = (DataGridViewComboBoxCell)row.Cells[name];
        cell.Value = null;
        cell.DataSource = options;
        cell.Value = selected;
    }

    private static DataGridViewTextBoxColumn TextColumn(string key, string heading, float width, bool readOnly = false) =>
        new() { Name = key, HeaderText = heading, FillWeight = width, ReadOnly = readOnly,
            SortMode = DataGridViewColumnSortMode.NotSortable, MaxInputLength = 22 };

    private static DataGridViewComboBoxColumn ComboColumn(string key, string heading, float width) =>
        new() { Name = key, HeaderText = heading, FillWeight = width, DisplayMember = nameof(PurchaseChoice.Caption),
            ValueMember = nameof(PurchaseChoice.Id), ValueType = typeof(long), SortMode = DataGridViewColumnSortMode.NotSortable };
}
