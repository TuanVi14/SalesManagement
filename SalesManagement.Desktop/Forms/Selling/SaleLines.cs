using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Selling;
using SalesManagement.Desktop.Forms.Catalog;
using SalesManagement.Desktop.Forms.Purchasing;
using System.Numerics;

namespace SalesManagement.Desktop.Forms.Selling;

internal sealed class SaleLines : DataGridView
{
    private sealed class ProductRow(long id, long? unit)
    {
        internal long Id { get; } = id;
        internal long? Unit { get; set; } = unit;
    }

    private IReadOnlyList<PurchaseChoice> _warehouses = [];
    private IReadOnlyDictionary<long, PurchaseChoice> _units = new Dictionary<long, PurchaseChoice>();
    private bool _updating;

    internal SaleLines()
    {
        Name = "SaleLines";
        AccessibleName = "Các dòng hàng bán";
        Dock = DockStyle.Fill;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        RowHeadersVisible = true;
        BackgroundColor = Color.White;
        MultiSelect = false;
        ShowCellToolTips = true;
        StandardTab = false;
        Columns.AddRange(TextColumn("code", "Mã hàng", 70, readOnly: true),
            TextColumn("name", "Tên hàng", 140, readOnly: true), ComboColumn("warehouse", "Kho", 110),
            ComboColumn("unit", "Đơn vị", 80), TextColumn("quantity", "Số lượng", 65),
            TextColumn("baseQuantity", "SL cơ sở", 65, readOnly: true),
            TextColumn("available", "Tồn khả dụng", 90, readOnly: true),
            TextColumn("price", "Đơn giá bán (đ)", 100), new DataGridViewCheckBoxColumn
            { Name = "promotion", HeaderText = "KM", Width = 45, SortMode = DataGridViewColumnSortMode.NotSortable },
            TextColumn("amount", "Tiền hàng (đ)", 95, readOnly: true),
            TextColumn("net", "Sau CK (đ)", 85, readOnly: true));
        CellValueChanged += (_, e) =>
        {
            if (_updating || e.RowIndex < 0 || e.ColumnIndex < 0 || Columns[e.ColumnIndex].Name is "amount" or "net" or "baseQuantity" or "available") return;
            var row = Rows[e.RowIndex];
            if (Columns[e.ColumnIndex].Name == "unit" && row.Tag is ProductRow product)
            {
                var unit = row.Cells["unit"].Value as long?;
                if (product.Unit != unit && row.Cells["promotion"].Value is false)
                    row.Cells["price"].Value = null;
                product.Unit = unit;
            }
            if (Columns[e.ColumnIndex].Name == "promotion" && row.Cells["promotion"].Value is true)
                row.Cells["price"].Value = "0";
            UpdateAmount(row);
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

    internal void AddProduct(ProductResponse product, long? firstWarehouse, string? barcode)
    {
        if (RowCount >= 500) return;
        var activeUnits = ActiveUnits(product);
        var scanned = product.Units.FirstOrDefault(unit => unit.IsActive && unit.Barcode is not null &&
            unit.Barcode.Equals(barcode, StringComparison.OrdinalIgnoreCase));
        var preferred = scanned?.UnitId ?? product.BaseUnitId;
        var unitId = activeUnits.Any(unit => unit.Id == preferred) ? (long?)preferred : activeUnits.FirstOrDefault()?.Id;
        var price = unitId == product.BaseUnitId ? product.DefaultSalePrice : (decimal?)null;
        var row = AddRow(product.Id, product.Code, product.Name, firstWarehouse, unitId, activeUnits, 1, price, false,
            price is { } value ? decimal.Round(value, 0, MidpointRounding.AwayFromZero) : null);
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

    internal void Apply(IReadOnlyList<SaleLineResponse> lines, IReadOnlyDictionary<long, ProductResponse> products, bool posted)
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
                var row = Rows[Rows.Count - 1];
                if (posted) row.Cells["price"].Value = PurchaseUi.Amount(line.UnitPrice);
                row.Cells["baseQuantity"].Value = PurchaseUi.Amount(line.QuantityBase);
                SetFactorTooltip(row, line.FactorToBase);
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

    internal bool TryRead(out IReadOnlyList<SaleLineRequest> lines, out string? error)
    {
        var result = new List<SaleLineRequest>();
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
                return Reject(row, "warehouse", "Chọn kho xuất.", out error);
            if (row.Cells["unit"].Value is not long unit)
                return Reject(row, "unit", "Chọn đơn vị tính.", out error);
            if (SelectedUnit(row) is not { Available: true })
                return Reject(row, "unit", "Đơn vị hoặc hàng không còn sử dụng. Chọn lại hoặc thay hàng.", out error);
            if (!CatalogPages.TryAmount(row.Cells["quantity"].Value as string, out var quantity) || quantity <= 0 ||
                BaseQuantity(row) is null)
                return Reject(row, "quantity", "Số lượng phải lớn hơn 0 và có tối đa 6 chữ số thập phân.", out error);
            if (!CatalogPages.TryAmount(row.Cells["price"].Value as string, out var price))
                return Reject(row, "price", "Nhập đơn giá bán không âm, tối đa 6 chữ số thập phân.", out error);
            var promotion = row.Cells["promotion"].Value is true;
            if (promotion && price != 0)
                return Reject(row, "price", "Dòng khuyến mại phải có đơn giá bằng 0.", out error);
            if (!promotion && price == 0)
                return Reject(row, "price", "Nhập đơn giá bán hoặc đánh dấu khuyến mại.", out error);
            result.Add(new SaleLineRequest(((ProductRow)row.Tag!).Id, warehouse, unit, quantity, price, promotion));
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
        IReadOnlyList<PurchaseChoice> units, decimal quantity, decimal? price, bool promotion, decimal? amount, decimal? net = null)
    {
        var changed = _updating;
        _updating = true;
        try
        {
            var row = Rows[Rows.Add()];
            row.Tag = new ProductRow(productId, unit);
            var warehouses = warehouse is { } id && _warehouses.All(item => item.Id != id)
                ? [.. _warehouses, new PurchaseChoice(id, $"Kho #{id}")] : _warehouses.ToArray();
            SetChoices(row, "warehouse", warehouses, warehouse);
            SetChoices(row, "unit", units.ToArray(), unit);
            row.Cells["code"].Value = code;
            row.Cells["name"].Value = name;
            row.Cells["name"].ToolTipText = name;
            row.Cells["code"].ToolTipText = code;
            row.Cells["quantity"].Value = PurchaseUi.Entry(quantity);
            row.Cells["price"].Value = price is { } value ? PurchaseUi.Entry(value) : null;
            row.Cells["price"].ToolTipText = "Đơn giá bán cho đơn vị đã chọn.";
            row.Cells["promotion"].Value = promotion;
            row.Cells["amount"].Value = amount is { } gross ? PurchaseUi.Amount(gross) : "—";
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

    private static decimal? BaseQuantity(DataGridViewRow row)
    {
        var choice = SelectedUnit(row);
        if (choice is null || !CatalogPages.TryAmount(row.Cells["quantity"].Value as string, out var quantity))
            return null;
        try
        {
            var rounded = decimal.Round(quantity * choice.Factor, 6, MidpointRounding.AwayFromZero);
            return rounded is > 0 and <= 9_999_999_999_999.999999m ? rounded : null;
        }
        catch (OverflowException) { return null; }
    }

    private static void UpdateBaseQuantity(DataGridViewRow row)
    {
        row.Cells["baseQuantity"].Value = BaseQuantity(row) is { } value ? PurchaseUi.Amount(value) : "—";
        SetFactorTooltip(row, SelectedUnit(row)?.Factor);
    }

    private static void SetFactorTooltip(DataGridViewRow row, decimal? factor)
    {
        var text = factor is { } value ? $"Hệ số quy đổi: {PurchaseUi.Amount(value)}" : "";
        row.Cells["unit"].ToolTipText = text;
        row.Cells["baseQuantity"].ToolTipText = text;
    }

    internal IEnumerable<(long Warehouse, long Product)> StockKeys() =>
        Rows.Cast<DataGridViewRow>().Select(StockKey).OfType<(long Warehouse, long Product)>().Distinct();

    internal bool ShowAvailability(IReadOnlyDictionary<(long Warehouse, long Product), StockAvailabilityResponse> availability)
    {
        var requests = Rows.Cast<DataGridViewRow>().Where(row => StockKey(row).HasValue)
            .GroupBy(row => StockKey(row)!.Value)
            .ToDictionary(group => group.Key, group => group.Sum(row => BaseQuantity(row) ?? 0m));
        var insufficient = false;
        foreach (DataGridViewRow row in Rows)
        {
            var cell = row.Cells["available"];
            var found = StockKey(row) is { } key && availability.TryGetValue(key, out var stock)
                ? stock : null;
            var shortStock = found is not null && requests[(found.WarehouseId, found.ProductId)] > found.QuantityBase;
            insufficient |= shortStock;
            cell.Value = found is null ? "—" : PurchaseUi.Amount(found.QuantityBase);
            cell.Style.ForeColor = shortStock ? Color.Firebrick : ForeColor;
            cell.ToolTipText = found is null ? "" :
                $"Tồn cơ sở lúc {found.AsOfUtc.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm:ss} · " +
                $"Tổng cần xuất {PurchaseUi.Amount(requests[(found.WarehouseId, found.ProductId)])}";
        }
        return insufficient;
    }

    private static (long Warehouse, long Product)? StockKey(DataGridViewRow row) =>
        row.Cells["warehouse"].Value is long warehouse && row.Tag is ProductRow product ? (warehouse, product.Id) : null;

    internal void ShowFieldError(int index, string? field, string message)
    {
        if (index < 0 || index >= RowCount) return;
        var row = Rows[index];
        var column = field?.ToLowerInvariant() switch
        {
            "productid" => "code", "warehouseid" => "warehouse", "unitid" => "unit",
            "quantity" => "quantity", "unitprice" => "price", "ispromotion" => "promotion", _ => "name"
        };
        row.ErrorText = message;
        row.Cells[column].ErrorText = message;
        CurrentCell = row.Cells[column];
    }

    internal void ClearFieldErrors()
    {
        foreach (DataGridViewRow row in Rows)
        {
            row.ErrorText = "";
            foreach (DataGridViewCell cell in row.Cells) cell.ErrorText = "";
        }
    }

    private static decimal? Gross(DataGridViewRow row)
    {
        if (!CatalogPages.TryAmount(row.Cells["quantity"].Value as string, out var quantity) ||
            !CatalogPages.TryAmount(row.Cells["price"].Value as string, out var price))
            return null;
        // Preserve all twelve fractional digits before rounding to VND.
        const decimal scale = 1_000_000m;
        return SaleEditor.RoundToVnd((BigInteger)(quantity * scale) * (BigInteger)(price * scale),
            (BigInteger)(scale * scale));
    }

    protected override bool ProcessDialogKey(Keys keyData) =>
        keyData == Keys.Enter && MoveToNextEditableCell() || base.ProcessDialogKey(keyData);

    protected override bool ProcessDataGridViewKey(KeyEventArgs e) =>
        e.KeyData == Keys.Enter && MoveToNextEditableCell() || base.ProcessDataGridViewKey(e);

    private bool MoveToNextEditableCell()
    {
        if (ReadOnly || CurrentCell is not { } cell || EditingControl is ComboBox { DroppedDown: true }) return false;
        if (!EndEdit()) return true;
        for (var index = cell.RowIndex * ColumnCount + cell.ColumnIndex + 1; index < RowCount * ColumnCount; index++)
        {
            var next = Rows[index / ColumnCount].Cells[index % ColumnCount];
            if (next.ReadOnly || !next.Visible) continue;
            CurrentCell = next;
            return true;
        }
        return false;
    }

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

    private static DataGridViewTextBoxColumn TextColumn(string key, string heading, int width, bool readOnly = false) =>
        new() { Name = key, HeaderText = heading, Width = width, ReadOnly = readOnly,
            SortMode = DataGridViewColumnSortMode.NotSortable, MaxInputLength = 22 };

    private static DataGridViewComboBoxColumn ComboColumn(string key, string heading, int width) =>
        new() { Name = key, HeaderText = heading, Width = width, DisplayMember = nameof(PurchaseChoice.Caption),
            ValueMember = nameof(PurchaseChoice.Id), ValueType = typeof(long), SortMode = DataGridViewColumnSortMode.NotSortable };
}
