using SalesManagement.Core.Domain.Catalog;

namespace SalesManagement.Tests.Unit.Inventory;

public sealed class QuantityConversionTests
{
    [Fact]
    public void ConvertsTwoCartonsAndThreeBottlesToTwentySevenBaseUnits()
    {
        var cartons = QuantityConversion.ToBaseQuantity(2m, 12m);
        var bottles = QuantityConversion.ToBaseQuantity(3m, 1m);
        Assert.Equal(27m, cartons + bottles);
    }

    [Fact]
    public void SupportsSixDecimalsAndRoundsMidpointAwayFromZero()
    {
        Assert.Equal(3.125m, QuantityConversion.ToBaseQuantity(1.25m, 2.5m));
        Assert.Equal(0.000001m, QuantityConversion.ToBaseQuantity(0.000001m, 0.5m));
        Assert.True(QuantityConversion.FitsCatalogDecimal(9999999999999.999999m));
        Assert.False(QuantityConversion.FitsCatalogDecimal(10000000000000m));
    }

    [Fact]
    public void RejectsNonPositiveQuantitiesAndFactorsAndOutOfRangeResults()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityConversion.ToBaseQuantity(0m, 1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityConversion.ToBaseQuantity(1m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityConversion.ToBaseQuantity(1m, -1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityConversion.ToBaseQuantity(1m, 0.0000001m));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityConversion.ToBaseQuantity(0.000001m, 0.1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityConversion.ToBaseQuantity(9999999999999m, 2m));
    }
}
