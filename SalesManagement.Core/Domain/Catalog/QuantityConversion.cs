namespace SalesManagement.Core.Domain.Catalog;

public static class QuantityConversion
{
    private const decimal MaxValue = 9999999999999.999999m;

    public static bool FitsCatalogDecimal(decimal value) =>
        value is >= 0 and <= MaxValue && decimal.Round(value, 6) == value;

    public static decimal ToBaseQuantity(decimal quantity, decimal factor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(factor);
        if (!FitsCatalogDecimal(quantity) || !FitsCatalogDecimal(factor))
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity and factor must fit decimal(19,6).");

        var rounded = decimal.Round(quantity * factor, 6, MidpointRounding.AwayFromZero);
        if (rounded is <= 0 or > MaxValue)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Base quantity must fit decimal(19,6).");

        return rounded;
    }
}
