using System.Numerics;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Sales;

public sealed record SalePriceLine(
    int LineNo,
    int Quantity,
    decimal CatalogUnitPrice,
    decimal ChargedUnitPrice,
    decimal MinimumUnitPrice);

public sealed record PricedSaleLine(
    int LineNo,
    decimal GrossAmount,
    decimal LineDiscount,
    decimal AllocatedInvoiceDiscount,
    decimal NetAmount,
    bool IsBelowMinimum);

public sealed record SalePricing(
    IReadOnlyList<PricedSaleLine> Lines,
    decimal GrossGoods,
    decimal LineDiscountTotal,
    decimal InvoiceDiscountTotal,
    decimal GoodsNet,
    decimal DeliveryFee,
    decimal Total);

/// <summary>Calculates invoice amounts from the prices authorized by the caller.</summary>
public static class SaleCalculator
{
    public static SalePricing Calculate(
        IEnumerable<SalePriceLine> lines,
        decimal discountInput = 0m,
        SaleDiscountMode discountMode = SaleDiscountMode.Amount,
        decimal deliveryFee = 0m)
    {
        ArgumentNullException.ThrowIfNull(lines);
        SalesMoney.Amount(deliveryFee, nameof(deliveryFee));

        var amounts = lines.Select(CalculateLineBase).OrderBy(line => line.Input.LineNo).ToArray();
        if (amounts.Length == 0 || amounts.Select(line => line.Input.LineNo).Distinct().Count() != amounts.Length)
        {
            throw new ArgumentException("A sale requires at least one line and unique line numbers.", nameof(lines));
        }

        decimal grossGoods = SalesMoney.Amount(amounts.Sum(line => line.Gross), nameof(lines));
        decimal goodsBeforeInvoiceDiscount = amounts.Sum(line => line.DiscountBase);
        decimal invoiceDiscount = Discount(goodsBeforeInvoiceDiscount, discountInput, discountMode);
        var allocations = AllocateDiscount(amounts, goodsBeforeInvoiceDiscount, invoiceDiscount);
        var pricedLines = amounts.Select((line, index) => ApplyAllocation(line, allocations[index])).ToArray();
        decimal goodsNet = goodsBeforeInvoiceDiscount - invoiceDiscount;

        return new SalePricing(
            Array.AsReadOnly(pricedLines),
            grossGoods,
            grossGoods - goodsBeforeInvoiceDiscount,
            invoiceDiscount,
            goodsNet,
            deliveryFee,
            SalesMoney.Amount(goodsNet + deliveryFee, nameof(deliveryFee)));
    }

    private static LineBase CalculateLineBase(SalePriceLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line.LineNo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line.Quantity);
        SalesMoney.Amount(line.CatalogUnitPrice, nameof(line.CatalogUnitPrice));
        SalesMoney.Amount(line.ChargedUnitPrice, nameof(line.ChargedUnitPrice));
        SalesMoney.Amount(line.MinimumUnitPrice, nameof(line.MinimumUnitPrice));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(line.ChargedUnitPrice, line.CatalogUnitPrice);

        return new LineBase(line, line.Quantity * line.CatalogUnitPrice, line.Quantity * line.ChargedUnitPrice);
    }

    private static decimal Discount(decimal goods, decimal input, SaleDiscountMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);

        if (goods == 0m && input != 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "A discount requires a positive goods amount.");
        }

        if (mode == SaleDiscountMode.Percentage)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(input, 100m);
            return Money.Percentage(goods, input);
        }

        if (mode != SaleDiscountMode.Amount)
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        SalesMoney.Amount(input, nameof(input));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(input, goods);
        return input;
    }

    private static decimal[] AllocateDiscount(LineBase[] lines, decimal goods, decimal discount)
    {
        var allocations = new decimal[lines.Length];
        if (discount == 0m)
        {
            return allocations;
        }

        var totalCents = new BigInteger(goods * 100m);
        var discountCents = new BigInteger(discount * 100m);
        var remainders = new BigInteger[lines.Length];
        BigInteger unallocated = discountCents;

        for (int index = 0; index < lines.Length; index++)
        {
            var lineCents = new BigInteger(lines[index].DiscountBase * 100m);
            BigInteger share = BigInteger.DivRem(discountCents * lineCents, totalCents, out remainders[index]);
            allocations[index] = (decimal)share / 100m;
            unallocated -= share;
        }

        int centsLeft = (int)unallocated;
        // Lines are already in line-number order. LINQ's stable ordering preserves it for ties.
        foreach (int index in Enumerable.Range(0, lines.Length).OrderByDescending(index => remainders[index]).Take(centsLeft))
        {
            allocations[index] += 0.01m;
        }

        return allocations;
    }

    private static PricedSaleLine ApplyAllocation(LineBase line, decimal allocation)
    {
        decimal net = line.DiscountBase - allocation;

        return new PricedSaleLine(
            line.Input.LineNo,
            line.Gross,
            line.Gross - line.DiscountBase,
            allocation,
            net,
            net < line.Input.MinimumUnitPrice * line.Input.Quantity);
    }

    private sealed record LineBase(SalePriceLine Input, decimal Gross, decimal DiscountBase);
}
