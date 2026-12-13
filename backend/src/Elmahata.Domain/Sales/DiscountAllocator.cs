using System.Numerics;

namespace Elmahata.Domain.Sales;

internal static class DiscountAllocator
{
    // Callers supply nonnegative line amounts in line-number order and a discount no greater than their sum.
    internal static decimal[] Allocate(decimal[] bases, decimal goods, decimal discount)
    {
        var allocations = new decimal[bases.Length];
        if (discount == 0m)
        {
            return allocations;
        }

        var totalCents = new BigInteger(goods * 100m);
        var discountCents = new BigInteger(discount * 100m);
        var remainders = new BigInteger[bases.Length];
        BigInteger unallocated = discountCents;

        for (int index = 0; index < bases.Length; index++)
        {
            var lineCents = new BigInteger(bases[index] * 100m);
            BigInteger share = BigInteger.DivRem(discountCents * lineCents, totalCents, out remainders[index]);
            allocations[index] = (decimal)share / 100m;
            unallocated -= share;
        }

        // Stable ordering preserves the line-number tie-breaker.
        foreach (int index in Enumerable.Range(0, bases.Length)
            .OrderByDescending(index => remainders[index]).Take((int)unallocated))
        {
            allocations[index] += 0.01m;
        }

        return allocations;
    }
}
