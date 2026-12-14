using Elmahata.Application.Abstractions;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Elmahata.Application.Stock;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

/// <summary>Prices a cashier draft and observes availability without writing to stock or the ledger.</summary>
public sealed class SalePreviewService
{
    private const int MaxLines = 100;
    private const int MaxSelectedUnits = 1_000;
    private const string MinimumOverridePermission = "Sales.SellBelowMinPrice";

    private static readonly Error InvalidItems = Error.Validation("راجع أصناف الفاتورة والكميات والأجهزة المختارة.");
    private static readonly Error InvalidPricing = Error.Validation("راجع سعر القطعة وقيمة الخصم ورسوم التوصيل.", "sale_pricing_invalid");

    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly VariantLookupReader _catalog;
    private readonly CatalogAccess _access;
    private readonly CashierStockReader _stock;
    private readonly CashierPromotionPricing _pricing;
    private readonly ShippingQuoteService _shipping;

    public SalePreviewService(
        IAppDbContext context,
        StockBranchResolver branches,
        VariantLookupReader catalog,
        CatalogAccess access,
        CashierStockReader stock, CashierPromotionPricing pricing, ShippingQuoteService shipping)
    {
        _context = context;
        _branches = branches;
        _catalog = catalog;
        _access = access;
        _stock = stock;
        _pricing = pricing;
        _shipping = shipping;
    }

    public async Task<Result<SalePreview>> PreviewAsync(SalePreviewRequest request, CancellationToken cancellationToken)
    {
        var lines = request.Lines.OfType<SalePreviewLineRequest>().ToArray();
        if (lines.Length is 0 or > MaxLines || lines.Length != request.Lines.Count
            || lines.Any(line => line.VariantId <= 0 || line.Quantity is <= 0 or > 1_000_000))
        {
            return Result<SalePreview>.Failure(InvalidItems);
        }

        if (!request.IsDelivery && request.DeliveryFee != 0m)
        {
            return Result<SalePreview>.Failure(InvalidPricing);
        }

        var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);
        if (branch.IsFailure)
        {
            return Result<SalePreview>.Failure(branch.Error);
        }

        if (request.CustomerId is int customerId
            && !await _context.Customers.AnyAsync(customer => customer.Id == customerId && customer.IsActive, cancellationToken))
        {
            return Result<SalePreview>.Failure(Error.NotFound("العميل النشط غير موجود."));
        }

        if (request.IsDelivery && request.CustomerId is null)
        {
            return Result<SalePreview>.Failure(Error.Validation("التوصيل يحتاج إلى عميل معروف."));
        }

        var shipping = await _shipping.ForSaleAsync(branch.Value, request.IsDelivery, request.Shipping,
            lockForPosting: false, cancellationToken);
        if (shipping.IsFailure)
        {
            return Result<SalePreview>.Failure(shipping.Error);
        }

        var ids = lines.Select(line => line.VariantId).Distinct().ToArray();
        var variants = await _catalog.Sellable().Where(variant => ids.Contains(variant.Id))
            .Select(variant => new PreviewVariant(
                variant.Id, variant.DisplayName, variant.Product.IsSerialTracked, variant.SalePrice, variant.MinSalePrice))
            .ToDictionaryAsync(variant => variant.Id, cancellationToken);
        if (variants.Count != ids.Length)
        {
            return Result<SalePreview>.Failure(StockErrors.VariantNotFound);
        }

        if (!await SelectedUnitsMatchAsync(branch.Value, lines, variants, cancellationToken))
        {
            return Result<SalePreview>.Failure(InvalidItems);
        }

        var inputs = lines.Select(line =>
        {
            var variant = variants[line.VariantId];
            return new CashierPriceInput(variant.Id, line.Quantity, variant.SalePrice, variant.MinimumSalePrice, line.ChargedUnitPrice);
        }).ToArray();
        var priced = await _pricing.QuoteAsync(branch.Value, request.CustomerId, inputs, request.DiscountInput,
            request.DiscountMode, shipping.Value.Quote?.Amount ?? 0m, catalogChanged: false, lockedIds: null, cancellationToken);
        if (priced.IsFailure)
        {
            return Result<SalePreview>.Failure(priced.Error);
        }

        var quote = priced.Value;
        var pricing = quote.Pricing;
        var promotions = quote.Promotions.ToDictionary(promotion => promotion.LineNo);

        var available = await _stock.AvailableAsync(branch.Value,
            variants.ToDictionary(variant => variant.Key, variant => variant.Value.SerialTracked), cancellationToken);
        var requested = lines.GroupBy(line => line.VariantId).ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));

        var resultLines = pricing.Lines.Select((priced, index) =>
        {
            var line = lines[index];
            var price = quote.Prices[index];
            var variant = variants[line.VariantId];
            int quantity = available[line.VariantId];
            return new SalePreviewLine(
                priced.LineNo, variant.Id, variant.Name, line.Quantity, variant.SalePrice, price.ChargedUnitPrice,
                variant.MinimumSalePrice, priced.GrossAmount, priced.LineDiscount, priced.AllocatedInvoiceDiscount,
                priced.NetAmount, quantity, requested[variant.Id] > quantity,
                variant.SerialTracked && line.ProductUnitIds is not { Count: > 0 }, priced.IsBelowMinimum, promotions.GetValueOrDefault(priced.LineNo));
        }).ToArray();

        bool canOverride = pricing.Lines.Any(line => line.IsBelowMinimum)
            && await _access.HasAsync(MinimumOverridePermission, cancellationToken);

        return Result<SalePreview>.Success(new(
            branch.Value, request.CustomerId, resultLines, pricing.GrossGoods, pricing.LineDiscountTotal,
            pricing.InvoiceDiscountTotal, pricing.GoodsNet, pricing.DeliveryFee, pricing.Total, canOverride, quote.Fingerprint, shipping.Value.Quote));
    }

    private async Task<bool> SelectedUnitsMatchAsync(
        int branchId,
        SalePreviewLineRequest[] lines,
        IReadOnlyDictionary<int, PreviewVariant> variants,
        CancellationToken cancellationToken)
    {
        var selected = new Dictionary<long, int>();

        foreach (var line in lines)
        {
            if (line.ProductUnitIds is not { Count: > 0 } units)
            {
                continue;
            }

            if (!variants[line.VariantId].SerialTracked || units.Count != line.Quantity
                || units.Count > MaxSelectedUnits - selected.Count)
            {
                return false;
            }

            foreach (long id in units)
            {
                if (id <= 0 || !selected.TryAdd(id, line.VariantId))
                {
                    return false;
                }
            }
        }

        if (selected.Count == 0)
        {
            return true;
        }

        long[] ids = [.. selected.Keys];
        var available = await _stock.SellableUnits(branchId).Where(unit => ids.Contains(unit.Id))
            .Select(unit => new { unit.Id, unit.VariantId })
            .ToListAsync(cancellationToken);

        return available.Count == selected.Count && available.All(unit => selected[unit.Id] == unit.VariantId);
    }

    private sealed record PreviewVariant(int Id, string Name, bool SerialTracked, decimal SalePrice, decimal MinimumSalePrice);
}
