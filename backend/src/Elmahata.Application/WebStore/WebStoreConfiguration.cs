using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebSettingsRequest(bool Enabled, int HoldMinutes);
public sealed record WebSettingsDetails(int BranchId, bool Enabled, int HoldMinutes);
public sealed record WebRouteRequest(int CompanyId);
public sealed record WebRouteDetails(int GovernorateId, int CompanyId);

public sealed class WebStoreConfiguration(IAppDbContext db, ShippingQuoteService shipping, IClock clock, WebBranchScope scope)
{
    public async Task<Result<WebSettingsDetails>> GetAsync(int branchId, CancellationToken token)
    {
        var settings = await db.WebStoreSettings.AsNoTracking().SingleOrDefaultAsync(row => row.BranchId == branchId, token);
        return settings is null
            ? Result<WebSettingsDetails>.Failure(Error.NotFound("إعدادات المتجر غير موجودة.", "web_settings_not_found"))
            : Result<WebSettingsDetails>.Success(Details(settings));
    }

    public async Task<Result<WebSettingsDetails>> SetAsync(int branchId, WebSettingsRequest request, CancellationToken token)
    {
        if (request.HoldMinutes <= 0)
        {
            return Result<WebSettingsDetails>.Failure(Error.Validation("مدة الحجز يجب أن تكون أكبر من صفر.", "web_hold_invalid"));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        if (!await db.Branches.AnyAsync(row => row.Id == branchId && row.IsActive, token))
        {
            return Result<WebSettingsDetails>.Failure(Error.NotFound("فرع المتجر غير متاح.", "web_branch_unavailable"));
        }

        if (request.Enabled)
        {
            var previous = await db.WebStoreSettings.SingleOrDefaultAsync(row => row.Enabled && row.BranchId != branchId, token);
            if (previous is not null)
            {
                previous.Enabled = false;
                await db.SaveChangesAsync(token);
            }
        }

        var settings = await db.WebStoreSettings.SingleOrDefaultAsync(row => row.BranchId == branchId, token);
        if (settings is null)
        {
            settings = new WebStoreSettings { BranchId = branchId };
            db.WebStoreSettings.Add(settings);
        }

        settings.Enabled = request.Enabled;
        settings.HoldMinutes = request.HoldMinutes;
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebSettingsDetails>.Success(Details(settings));
    }

    public async Task<Result<IReadOnlyList<WebRouteDetails>>> RoutesAsync(int branchId, CancellationToken token)
    {
        var rows = await db.WebDeliveryRoutes.AsNoTracking()
            .Where(row => row.BranchId == branchId && row.IsActive)
            .OrderBy(row => row.GovernorateId)
            .Select(row => new WebRouteDetails(row.GovernorateId, row.CompanyId)).ToListAsync(token);
        return Result<IReadOnlyList<WebRouteDetails>>.Success(rows);
    }

    public async Task<Result<WebRouteDetails>> SetRouteAsync(int branchId, int governorateId, WebRouteRequest request,
        CancellationToken token)
    {
        if (!await db.WebStoreSettings.AnyAsync(row => row.BranchId == branchId, token))
        {
            return Result<WebRouteDetails>.Failure(Error.NotFound("إعدادات المتجر غير موجودة.", "web_settings_not_found"));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var quote = await shipping.FindAsync(branchId, new ShippingRateSelection { CompanyId = request.CompanyId, GovernorateId = governorateId },
            lockForPosting: true, token);
        if (quote.IsFailure)
        {
            return Result<WebRouteDetails>.Failure(quote.Error);
        }

        var previous = await db.WebDeliveryRoutes.SingleOrDefaultAsync(
            row => row.BranchId == branchId && row.GovernorateId == governorateId && row.IsActive, token);
        if (previous?.CompanyId != request.CompanyId)
        {
            if (previous is not null)
            {
                previous.IsActive = false;
                await db.SaveChangesAsync(token);
            }

            db.WebDeliveryRoutes.Add(new WebDeliveryRoute
            {
                BranchId = branchId, GovernorateId = governorateId, CompanyId = request.CompanyId, IsActive = true,
            });
            await db.SaveChangesAsync(token);
        }

        await transaction.CommitAsync(token);
        return Result<WebRouteDetails>.Success(new(governorateId, request.CompanyId));
    }

    internal async Task<WebSettingsDetails?> ActiveAsync(CancellationToken token) =>
        await ActiveSettings().Select(settings => new WebSettingsDetails(settings.BranchId, settings.Enabled, settings.HoldMinutes))
            .SingleOrDefaultAsync(token);

    internal Task<WebCategoryVersion?> ActiveCategoryVersionAsync(CancellationToken token) =>
        ActiveSettings().Select(settings => new WebCategoryVersion(settings.BranchId, settings.RowVersion))
            .SingleOrDefaultAsync(token);

    private IQueryable<WebStoreSettings> ActiveSettings() =>
        from settings in db.WebStoreSettings.IgnoreQueryFilters().AsNoTracking()
        join branch in db.Branches.AsNoTracking() on settings.BranchId equals branch.Id
        where settings.Enabled && branch.IsActive && (scope.BranchId == null || settings.BranchId == scope.BranchId)
        select settings;

    public async Task<Result<ShippingQuote>> QuoteAsync(int governorateId, CancellationToken token)
    {
        var settings = await ActiveAsync(token);
        if (settings is null)
        {
            return Result<ShippingQuote>.Failure(Error.NotFound("المتجر غير متاح.", "web_store_unavailable"));
        }

        var companyId = await db.WebDeliveryRoutes.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.BranchId == settings.BranchId && row.GovernorateId == governorateId && row.IsActive)
            .Select(row => (int?)row.CompanyId).SingleOrDefaultAsync(token);
        return companyId is int id
            ? await shipping.FindAsync(settings.BranchId, new ShippingRateSelection { CompanyId = id, GovernorateId = governorateId }, false, token)
            : Result<ShippingQuote>.Failure(Error.NotFound("التوصيل غير متاح لهذه المحافظة.", "web_route_unavailable"));
    }

    public async Task<Result<WebHold>> NewHoldAsync(CancellationToken token)
    {
        var settings = await ActiveAsync(token);
        if (settings is null)
        {
            return Result<WebHold>.Failure(Error.NotFound("المتجر غير متاح.", "web_store_unavailable"));
        }

        var submittedAtUtc = clock.UtcNow;
        return Result<WebHold>.Success(new(settings.BranchId, submittedAtUtc, settings.HoldMinutes,
            submittedAtUtc.AddMinutes(settings.HoldMinutes)));
    }

    private static WebSettingsDetails Details(WebStoreSettings row) => new(row.BranchId, row.Enabled, row.HoldMinutes);
}

public sealed record WebHold(int BranchId, DateTime SubmittedAtUtc, int HoldMinutes, DateTime ExpiresAtUtc);
