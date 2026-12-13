using Elmahata.Domain.Common;
using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Promotions;

public sealed record CouponDiscount(
    SaleDiscountMode Mode, decimal Value, decimal? MaxDiscount = null, bool AllowOnDiscountedItems = false);

public enum CouponPriceStatus
{
    Applied = 1,
    NoEligibleGoods = 2,
    NoDiscount = 3,
    BelowMinimum = 4,
}

public sealed record CouponLineDiscount(int LineNo, decimal Amount);

public sealed record CouponPricing(CouponPriceStatus Status, decimal Discount, IReadOnlyList<CouponLineDiscount> Lines);

public static class CouponCalculator
{
    /// <summary>Allocates the coupon across merchandise already priced by the promotion calculator.</summary>
    public static CouponPricing Calculate(CouponDiscount coupon, IEnumerable<SalePriceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(coupon);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(coupon.Value);
        SalesMoney.Amount(coupon.Value, nameof(coupon.Value));
        if (!Enum.IsDefined(coupon.Mode) || (coupon.Mode == SaleDiscountMode.Percentage && coupon.Value > 100m))
        {
            throw new ArgumentOutOfRangeException(nameof(coupon));
        }

        if (coupon.MaxDiscount is { } cap)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);
            SalesMoney.Amount(cap, nameof(coupon.MaxDiscount));
        }

        // The existing sale calculator validates money, quantities and unique line numbers.
        var ordered = lines.OrderBy(line => line.LineNo).ToArray();
        if (ordered.Length == 0)
        {
            return new CouponPricing(CouponPriceStatus.NoEligibleGoods, 0m, []);
        }

        var sale = SaleCalculator.Calculate(ordered);
        var eligible = ordered.Select((line, index) => (Input: line, Priced: sale.Lines[index]))
            .Where(line => line.Priced.NetAmount > 0m &&
                (coupon.AllowOnDiscountedItems || line.Priced.LineDiscount == 0m))
            .ToArray();
        decimal goods = eligible.Sum(line => line.Priced.NetAmount);
        if (goods == 0m)
        {
            return new CouponPricing(CouponPriceStatus.NoEligibleGoods, 0m, []);
        }

        decimal requested = coupon.Mode == SaleDiscountMode.Percentage ? Money.Percentage(goods, coupon.Value) : coupon.Value;
        decimal discount = Math.Min(requested, Math.Min(goods, coupon.MaxDiscount ?? goods));
        if (discount == 0m)
        {
            return new CouponPricing(CouponPriceStatus.NoDiscount, 0m, []);
        }

        var allocations = DiscountAllocator.Allocate(eligible.Select(line => line.Priced.NetAmount).ToArray(), goods, discount);
        var discounts = new List<CouponLineDiscount>();
        for (int index = 0; index < eligible.Length; index++)
        {
            var line = eligible[index];
            decimal share = allocations[index];
            if (share <= 0m)
            {
                continue;
            }

            if (line.Priced.NetAmount - share < line.Input.MinimumUnitPrice * line.Input.Quantity)
            {
                return new CouponPricing(CouponPriceStatus.BelowMinimum, 0m, []);
            }

            discounts.Add(new CouponLineDiscount(line.Input.LineNo, share));
        }

        return new CouponPricing(CouponPriceStatus.Applied, discount, discounts.AsReadOnly());
    }
}
