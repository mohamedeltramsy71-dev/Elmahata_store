using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

internal sealed record SaleShippingPricing(ShippingQuote? Quote);

public sealed class ShippingQuoteService(IAppDbContext db, StockBranchResolver branches, IShippingRowLocks locks, IClock clock)
{
    public async Task<Result<ShippingQuote>> QuoteAsync(QuoteShippingRateRequest request, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(request.BranchId, token);
        return branch.IsFailure
            ? Result<ShippingQuote>.Failure(branch.Error)
            : await FindAsync(branch.Value, request, lockForPosting: false, token);
    }

    internal async Task<Result<SaleShippingPricing>> ForSaleAsync(int branchId, bool isDelivery, ShippingRateSelection? selection,
        bool lockForPosting, CancellationToken token)
    {
        if (!isDelivery)
        {
            return selection is null
                ? Result<SaleShippingPricing>.Success(new SaleShippingPricing(null))
                : Result<SaleShippingPricing>.Failure(Error.Validation("اختيار تعريفة الشحن متاح لفاتورة التوصيل فقط."));
        }

        if (selection is null)
        {
            return Result<SaleShippingPricing>.Failure(Error.Validation(
                "اختر شركة الشحن والمحافظة لتحديد التعريفة.", "shipping_rate_selection_required"));
        }

        var result = await FindAsync(branchId, selection, lockForPosting, token);
        return result.IsSuccess ? Result<SaleShippingPricing>.Success(new SaleShippingPricing(result.Value)) : Result<SaleShippingPricing>.Failure(result.Error);
    }

    internal async Task<Result<ShippingQuote>> FindAsync(int branchId, ShippingRateSelection selection, bool lockForPosting,
        CancellationToken token)
    {
        if (!await db.Branches.AnyAsync(row => row.Id == branchId && row.IsActive, token))
        {
            return Result<ShippingQuote>.Failure(Error.NotFound("الفرع غير متاح لتسعير الشحن.", "shipping_branch_unavailable"));
        }

        if (lockForPosting)
        {
            await locks.RatesAsync(selection.CompanyId, selection.GovernorateId, token);
            await locks.DirectoryAsync(selection.CompanyId, selection.GovernorateId, token);
        }

        var at = clock.UtcNow;
        var quote = await (from rate in db.ShippingRates.AsNoTracking()
                           join company in db.ShippingCompanies.AsNoTracking() on rate.CompanyId equals company.Id
                           join governorate in db.Governorates.AsNoTracking() on rate.GovernorateId equals governorate.Id
                           where rate.CompanyId == selection.CompanyId && rate.GovernorateId == selection.GovernorateId
                               && company.IsActive && governorate.IsActive
                               && rate.EffectiveFromUtc <= at && (rate.EffectiveToUtc == null || rate.EffectiveToUtc > at)
                           select new ShippingQuote(branchId, company.Id, company.Name, governorate.Id, governorate.NameAr,
                               rate.Id, rate.Amount, rate.EffectiveFromUtc, rate.EffectiveToUtc, at))
            .SingleOrDefaultAsync(token);
        return quote is null
            ? Result<ShippingQuote>.Failure(Error.NotFound(
                "لا توجد تعريفة شحن سارية للشركة والمحافظة المحددتين.", "shipping_rate_unavailable"))
            : Result<ShippingQuote>.Success(quote);
    }
}
