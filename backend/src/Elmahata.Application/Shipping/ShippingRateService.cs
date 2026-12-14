using System.Globalization;
using System.Linq.Expressions;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class ShippingRateService(
    IAppDbContext db, IShippingRowLocks locks, IClock clock, ICurrentUser actor, IActivityLogger activity)
{
    private static readonly Error NotFound = Error.NotFound("تعريفة الشحن غير موجودة.", "shipping_rate_not_found");
    private static readonly Error Overlap = Error.Conflict(
        "تاريخ بدء التعريفة يتداخل مع نسخة محفوظة.", "shipping_rate_overlap");

    private static readonly Expression<Func<ShippingRate, ShippingRateDetails>> Project =
        rate => new ShippingRateDetails(rate.Id, rate.CompanyId, rate.GovernorateId, rate.Amount,
            rate.EffectiveFromUtc, rate.EffectiveToUtc, rate.CreatedById, rate.CreatedAtUtc);

    public async Task<PagedResult<ShippingRateDetails>> ListAsync(ShippingRateListQuery query, CancellationToken token)
    {
        var rates = db.ShippingRates.AsNoTracking();
        if (query.CompanyId is int companyId)
        {
            rates = rates.Where(rate => rate.CompanyId == companyId);
        }

        if (query.GovernorateId is int governorateId)
        {
            rates = rates.Where(rate => rate.GovernorateId == governorateId);
        }

        var total = await rates.CountAsync(token);
        var items = await rates.OrderByDescending(rate => rate.EffectiveFromUtc).ThenByDescending(rate => rate.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).Select(Project).ToListAsync(token);
        return new PagedResult<ShippingRateDetails>(items, query.Page, query.PageSize, total);
    }

    public async Task<Result<ShippingRateDetails>> GetAsync(long id, CancellationToken token)
    {
        var rate = await db.ShippingRates.AsNoTracking().Where(rate => rate.Id == id)
            .Select(Project).SingleOrDefaultAsync(token);
        return rate is null ? Result<ShippingRateDetails>.Failure(NotFound) : Result<ShippingRateDetails>.Success(rate);
    }

    public async Task<Result<ShippingRateDetails>> PublishAsync(PublishShippingRateRequest request, CancellationToken token)
    {
        if (actor.UserId is not int userId || userId <= 0)
        {
            return Result<ShippingRateDetails>.Failure(Error.Forbidden("يلزم تسجيل الدخول كمستخدم مخوّل."));
        }

        if (request.Amount is not decimal amount)
        {
            return Result<ShippingRateDetails>.Failure(Error.Validation(ValidationMessages.CashAmount));
        }

        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.RatesAsync(request.CompanyId, request.GovernorateId, token);
        if (!await db.ShippingCompanies.AnyAsync(row => row.Id == request.CompanyId && row.IsActive, token)
            || !await db.Governorates.AnyAsync(row => row.Id == request.GovernorateId && row.IsActive, token))
        {
            return Result<ShippingRateDetails>.Failure(Error.NotFound(
                "اختر شركة شحن ومحافظة مفعّلتين.", "shipping_rate_directory_unavailable"));
        }

        var now = clock.UtcNow;
        var start = request.EffectiveFromUtc ?? now;
        if (start < now)
        {
            return Result<ShippingRateDetails>.Failure(Error.Validation(
                "لا يمكن بدء تعريفة بأثر رجعي.", "shipping_rate_start_in_past"));
        }

        var latest = await db.ShippingRates.Where(rate =>
                rate.CompanyId == request.CompanyId && rate.GovernorateId == request.GovernorateId)
            .OrderByDescending(rate => rate.EffectiveFromUtc).FirstOrDefaultAsync(token);
        if (latest is not null && (start <= latest.EffectiveFromUtc || latest.EffectiveToUtc > start))
        {
            return Result<ShippingRateDetails>.Failure(Overlap);
        }

        if (latest is not null && latest.EffectiveToUtc is null)
        {
            var before = Details(latest);
            latest.EffectiveToUtc = start;
            Record(ActivityActions.ShippingRateSuperseded, latest, before);
            // Release the filtered unique index slot before inserting the next open version.
            await db.SaveChangesAsync(token);
        }

        var rate = new ShippingRate
        {
            CompanyId = request.CompanyId,
            GovernorateId = request.GovernorateId,
            Amount = amount,
            EffectiveFromUtc = start,
            CreatedAtUtc = now,
            CreatedById = userId,
        };
        db.ShippingRates.Add(rate);
        await db.SaveChangesAsync(token);
        Record(ActivityActions.ShippingRatePublished, rate, before: null);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return Result<ShippingRateDetails>.Success(Details(rate));
    }

    public async Task<Result<ShippingRateDetails>> StopAsync(long id, StopShippingRateRequest request, CancellationToken token)
    {
        var key = await db.ShippingRates.AsNoTracking().Where(rate => rate.Id == id)
            .Select(rate => new { rate.CompanyId, rate.GovernorateId }).SingleOrDefaultAsync(token);
        if (key is null)
        {
            return Result<ShippingRateDetails>.Failure(NotFound);
        }

        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.RatesAsync(key.CompanyId, key.GovernorateId, token);
        var rate = await db.ShippingRates.SingleOrDefaultAsync(row => row.Id == id, token);
        if (rate is null)
        {
            return Result<ShippingRateDetails>.Failure(NotFound);
        }

        var now = clock.UtcNow;
        var stop = request.EffectiveToUtc ?? now;
        if (rate.EffectiveToUtc is DateTime existingEnd
            && (stop == existingEnd || request.EffectiveToUtc is null && existingEnd <= now))
        {
            return Result<ShippingRateDetails>.Success(Details(rate));
        }

        if (stop < now || stop <= rate.EffectiveFromUtc)
        {
            return Result<ShippingRateDetails>.Failure(Error.Validation(
                "يجب أن ينتهي السعر بعد بدايته ومن دون أثر رجعي.", "shipping_rate_invalid_end"));
        }

        if (rate.EffectiveToUtc < stop)
        {
            return Result<ShippingRateDetails>.Failure(Error.Conflict(
                "لا يمكن تمديد نسخة سعر منتهية. أنشئ نسخة جديدة.", "shipping_rate_cannot_extend"));
        }

        var before = Details(rate);
        rate.EffectiveToUtc = stop;
        Record(ActivityActions.ShippingRateStopped, rate, before);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return Result<ShippingRateDetails>.Success(Details(rate));
    }

    private static ShippingRateDetails Details(ShippingRate rate) =>
        new(rate.Id, rate.CompanyId, rate.GovernorateId, rate.Amount,
            rate.EffectiveFromUtc, rate.EffectiveToUtc, rate.CreatedById, rate.CreatedAtUtc);

    private void Record(string action, ShippingRate rate, ShippingRateDetails? before) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.ShippingRate, rate.Id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = before,
            NewValues = Details(rate),
        });
}
