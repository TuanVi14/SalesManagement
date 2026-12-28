using System.Numerics;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Selling;
using SalesManagement.Core.Domain.Catalog;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Api.Selling;

public sealed partial class SalesService
{
    private const decimal MaxVnd = 9999999999999999999m;
    private const decimal QuantityScale = 1_000_000m;
    private const int MaxLines = 500;

    private async Task<PreparedDraft> PrepareDraftAsync(long storeId, SaleDraftRequest input, CancellationToken ct)
    {
        if (!IsSaleType(input.DocType))
            throw Invalid("docType", "invalid_sale_document_type");
        if (input.BusinessDate == default)
            throw Invalid("businessDate", "invalid_business_date");
        if (input.DueDate < input.BusinessDate)
            throw Invalid("dueDate", "sale_due_date_before_business_date");
        if (Clean(input.Note)?.Length > 1000)
            throw Invalid("note", "value_too_long");
        if (input.Lines is null || input.Lines.Count is 0 or > MaxLines || input.Lines.Any(x => x is null))
            throw Invalid("lines", "invalid_sale_line_count");

        var customer = input.PartnerId is { } partnerId ? await RequireCustomerAsync(storeId, partnerId, ct) : null;
        await RequireCashAccountAsync(storeId, input.PaidAmount, input.CashAccountId, ct);
        var lines = await PrepareLinesAsync(storeId, input.Lines, ct);
        var subtotal = lines.Sum(line => line.GrossAmount);
        if (subtotal > MaxVnd)
            throw Invalid("lines", "sale_subtotal_out_of_range");
        var discount = CalculateDiscount(subtotal, input.DiscountAmount, input.DiscountPercent);
        AllocateDiscount(lines, subtotal, discount);
        var total = subtotal - discount;
        if (input.PaidAmount > total)
            throw Invalid("paidAmount", "sale_payment_exceeds_total");

        if (customer is null && input.PaidAmount != total)
            throw Invalid("paidAmount", "retail_sale_payment_required");

        return new PreparedDraft(customer, lines, subtotal, discount, total);
    }

    private async Task<Partner> RequireCustomerAsync(long storeId, long partnerId, CancellationToken ct) =>
        await db.Partners.AsNoTracking().SingleOrDefaultAsync(x => x.StoreId == storeId && x.Id == partnerId &&
            x.IsCustomer && x.IsActive, ct) ?? throw Invalid("partnerId", "invalid_sale_customer");

    private async Task RequireCashAccountAsync(long storeId, decimal amount, long? cashAccountId, CancellationToken ct)
    {
        if (!IsVnd(amount))
            throw Invalid("paidAmount", "invalid_vnd_amount");
        if (amount == 0)
        {
            if (cashAccountId.HasValue)
                throw Invalid("cashAccountId", "cash_account_requires_payment");
            return;
        }

        if (cashAccountId is not { } id || !await db.CashAccounts.AnyAsync(x =>
            x.StoreId == storeId && x.Id == id && x.IsActive, ct))
            throw Invalid("cashAccountId", "invalid_sale_cash_account");
    }

    private async Task<List<DocumentLine>> PrepareLinesAsync(long storeId, IReadOnlyList<SaleLineRequest> requests, CancellationToken ct)
    {
        var productIds = requests.Select(x => x.ProductId).Distinct().ToArray();
        var warehouseIds = requests.Select(x => x.WarehouseId).Distinct().ToArray();
        var unitIds = requests.Select(x => x.UnitId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(x =>
            x.StoreId == storeId && x.IsActive && productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var warehouses = (await db.Warehouses.AsNoTracking().Where(x =>
            x.StoreId == storeId && x.IsActive && warehouseIds.Contains(x.Id))
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var units = await db.Units.AsNoTracking().Where(x => x.IsActive && unitIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        var factors = await db.ProductUnits.AsNoTracking().Where(x => x.StoreId == storeId && x.IsActive &&
            productIds.Contains(x.ProductId) && unitIds.Contains(x.UnitId)).ToDictionaryAsync(x => (x.ProductId, x.UnitId),
            x => x.FactorToBase, ct);

        var lines = new List<DocumentLine>(requests.Count);
        for (var i = 0; i < requests.Count; i++)
        {
            var input = requests[i];
            var field = $"lines[{i}]";
            if (!products.TryGetValue(input.ProductId, out var product))
                throw Invalid(field + ".productId", "invalid_sale_product");
            if (!warehouses.Contains(input.WarehouseId))
                throw Invalid(field + ".warehouseId", "invalid_sale_warehouse");
            if (!units.TryGetValue(input.UnitId, out var unit))
                throw Invalid(field + ".unitId", "invalid_sale_unit");
            if (!QuantityConversion.FitsCatalogDecimal(input.UnitPrice))
                throw Invalid(field + ".unitPrice", "invalid_sale_unit_price");
            if (input.IsPromotion && input.UnitPrice != 0)
                throw Invalid(field + ".unitPrice", "promotion_requires_zero_price");
            if (!input.IsPromotion && input.UnitPrice == 0)
                throw Invalid(field + ".unitPrice", "zero_price_requires_promotion");

            var factor = 1m;
            if (unit.Id != product.BaseUnitId && !factors.TryGetValue((product.Id, unit.Id), out factor))
                throw Invalid(field + ".unitId", "invalid_sale_product_unit");

            decimal quantityBase;
            try
            {
                quantityBase = QuantityConversion.ToBaseQuantity(input.Quantity, factor);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw Invalid(field + ".quantity", "invalid_sale_quantity");
            }

            var gross = CalculateGross(input.Quantity, input.UnitPrice, field);

            lines.Add(new DocumentLine
            {
                StoreId = storeId, LineNo = i + 1, ProductId = product.Id, WarehouseId = input.WarehouseId, UnitId = unit.Id,
                ProductNameSnapshot = product.Name, ProductCodeSnapshot = product.Code, UnitNameSnapshot = unit.Name,
                QuantityEntered = input.Quantity, FactorSnapshot = factor, QuantityBase = quantityBase, UnitPrice = input.UnitPrice,
                IsPromotion = input.IsPromotion, GrossAmount = gross, NetAmount = gross
            });
        }

        return lines;
    }

    private static decimal CalculateDiscount(decimal subtotal, decimal? amount, decimal? percent)
    {
        if (amount.HasValue && percent.HasValue)
            throw Invalid("discountAmount", "sale_discount_modes_conflict");
        if (amount is { } fixedAmount && (!IsVnd(fixedAmount) || fixedAmount > subtotal))
            throw Invalid("discountAmount", "invalid_sale_discount");
        if (percent is { } rate)
        {
            if (rate > 100 || !QuantityConversion.FitsCatalogDecimal(rate))
                throw Invalid("discountPercent", "invalid_sale_discount_percent");

            // VND and the six-decimal percentage are integers at their database scales.
            // Exact integer arithmetic keeps the result deterministic at the rounding midpoint.
            var denominator = (BigInteger)(100m * QuantityScale);
            var numerator = (BigInteger)subtotal * ToScaledQuantity(rate);
            return (decimal)RoundPositiveRatio(numerator, denominator);
        }

        return amount ?? 0;
    }

    private static void AllocateDiscount(IReadOnlyList<DocumentLine> lines, decimal subtotal, decimal discount)
    {
        if (discount == 0)
            return;

        var denominator = (BigInteger)subtotal;
        var remainders = new List<(DocumentLine Line, BigInteger Remainder)>(lines.Count);
        var allocatedTotal = 0m;
        foreach (var line in lines)
        {
            var allocated = BigInteger.DivRem((BigInteger)line.GrossAmount * (BigInteger)discount, denominator, out var remainder);
            line.AllocatedDiscount = (decimal)allocated;
            allocatedTotal += line.AllocatedDiscount;
            remainders.Add((line, remainder));
        }

        var unallocated = (int)(discount - allocatedTotal);
        foreach (var entry in remainders.OrderByDescending(x => x.Remainder).ThenBy(x => x.Line.LineNo).Take(unallocated))
            entry.Line.AllocatedDiscount++;
        foreach (var line in lines)
            line.NetAmount = line.GrossAmount - line.AllocatedDiscount;
    }

    private static bool IsVnd(decimal value) => value is >= 0 and <= MaxVnd && decimal.Truncate(value) == value;

    private static decimal CalculateGross(decimal quantity, decimal price, string lineField)
    {
        var rounded = RoundPositiveRatio(ToScaledQuantity(quantity) * ToScaledQuantity(price),
            (BigInteger)(QuantityScale * QuantityScale));
        return rounded <= (BigInteger)MaxVnd ? (decimal)rounded :
            throw Invalid(lineField + ".unitPrice", "sale_line_total_out_of_range");
    }

    private static BigInteger ToScaledQuantity(decimal value) => (BigInteger)(value * QuantityScale);

    private static BigInteger RoundPositiveRatio(BigInteger numerator, BigInteger denominator)
    {
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        return remainder * 2 >= denominator ? quotient + 1 : quotient;
    }

    private static OperationFailure Invalid(string field, string code) => new(422, code, field);

    private static OperationFailure Conflict(string field, string code) => new(409, code, field);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static bool IsSaleType(string? value) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value.Trim(), "sale", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value.Trim(), "1", StringComparison.Ordinal);

    private sealed record PreparedDraft(Partner? Customer, IReadOnlyList<DocumentLine> Lines,
        decimal Subtotal, decimal Discount, decimal Total);
}
