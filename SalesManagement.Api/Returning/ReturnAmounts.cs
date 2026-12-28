using System.Numerics;
using SalesManagement.Api.Opening;
using SalesManagement.Core.Domain.Entities;

namespace SalesManagement.Api.Returning;

internal static class ReturnAmounts
{
    internal const decimal MaxVnd = 9_999_999_999_999_999_999m;
    private const decimal QuantityScale = 1_000_000m;

    internal static decimal Historical(decimal originalAmount, decimal originalBase, decimal priorAmount,
        decimal priorBase, decimal returnBase)
    {
        var remainingAmount = originalAmount - priorAmount;
        if (remainingAmount < 0 || priorBase < 0 || priorBase + returnBase > originalBase)
            throw new OperationFailure(409, "return_original_allocation_conflict", "lines");
        if (priorBase + returnBase == originalBase)
            return remainingAmount;

        // A sequence of rounded partials may exhaust the original amount before the quantity.
        return Math.Min(remainingAmount, Proportional(originalAmount, returnBase, originalBase));
    }

    internal static decimal Proportional(decimal amount, decimal quantity, decimal totalQuantity) =>
        (decimal)RoundPositiveRatio((BigInteger)amount * Scaled(quantity), Scaled(totalQuantity));

    internal static void AllocateStockCost(IReadOnlyList<DocumentLine> lines, decimal totalCost, decimal quantity)
    {
        var denominator = Scaled(quantity);
        var allocations = lines.Select(line =>
        {
            var amount = BigInteger.DivRem((BigInteger)totalCost * Scaled(line.QuantityBase), denominator, out var remainder);
            return (Line: line, Amount: (decimal)amount, Remainder: remainder);
        }).OrderByDescending(x => x.Remainder).ThenBy(x => x.Line.LineNo).ToArray();
        var extras = (int)(totalCost - allocations.Sum(x => x.Amount));
        for (var index = 0; index < allocations.Length; index++)
        {
            var item = allocations[index];
            item.Line.CostAmount = item.Amount + (index < extras ? 1m : 0m);
        }
    }

    internal static decimal UnitCost(decimal amount, decimal quantity)
    {
        var scaled = RoundPositiveRatio((BigInteger)amount * (BigInteger)(QuantityScale * QuantityScale), Scaled(quantity));
        if (scaled > (BigInteger)MaxVnd)
            throw new OperationFailure(422, "return_unit_cost_out_of_range", "lines");
        return (decimal)scaled / QuantityScale;
    }

    private static BigInteger Scaled(decimal quantity) => (BigInteger)(quantity * QuantityScale);

    private static BigInteger RoundPositiveRatio(BigInteger numerator, BigInteger denominator)
    {
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        return remainder * 2 >= denominator ? quotient + 1 : quotient;
    }
}
