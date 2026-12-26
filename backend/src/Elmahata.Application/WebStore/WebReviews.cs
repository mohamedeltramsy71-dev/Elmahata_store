using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class PostWebReviewRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? ProductId { get; init; }

    [Range(1, 5, ErrorMessage = ValidationMessages.Range)]
    public int Stars { get; init; }

    [Range(1, 5, ErrorMessage = ValidationMessages.Range)]
    public int? ServiceStars { get; init; }

    [Range(1, 5, ErrorMessage = ValidationMessages.Range)]
    public int? DeliveryStars { get; init; }

    [MaxLength(1000, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Comment { get; init; }
}

public sealed record PublicWebReview(long Id, int Stars, int? ServiceStars, int? DeliveryStars, string? Comment, DateTime CreatedAtUtc);
public sealed record WebReviewPage(int Count, decimal? Average, IReadOnlyList<PublicWebReview> Items);
public sealed record AdminWebReview(PublicWebReview Review, long OrderId, int? ProductId, DateTime? HiddenAtUtc, int? HiddenById, string? Reason);

public sealed class WebReviews(IAppDbContext db, WebReviewAccess access, IShippingRowLocks locks, IClock clock, ICurrentUser user)
{
    private static readonly Error Ineligible = Error.Conflict("هذا الطلب أو المنتج غير مؤهل للتقييم.", "web_review_ineligible");

    public async Task<Result<PublicWebReview>> PostAsync(int branch, Guid id, WebStoreAccess? owner, string? secret,
        PostWebReviewRequest request, CancellationToken token)
    {
        string? comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        if (request.Stars is < 1 or > 5 || request.ServiceStars is < 1 or > 5 || request.DeliveryStars is < 1 or > 5 ||
            request.ProductId is <= 0 || comment?.Length > 1000 ||
            (request.ProductId.HasValue && (request.ServiceStars.HasValue || request.DeliveryStars.HasValue)))
            return Result<PublicWebReview>.Failure(Error.Validation("درجات التقييم غير صالحة.", "web_review_invalid"));

        var order = await access.AuthorizedAsync(branch, id, owner, secret, tracking: false, token);
        if (order is null) return Result<PublicWebReview>.Failure(WebReviewAccess.Missing);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.WebOrdersAsync(branch, [order.Id], token);
        if (await access.AuthorizedAsync(branch, id, owner, secret, tracking: false, token) is null)
            return Result<PublicWebReview>.Failure(WebReviewAccess.Missing);
        if (!await DeliveredAsync(db, branch, order.Id, token))
            return Result<PublicWebReview>.Failure(Ineligible);

        var existing = await db.WebReviews.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == branch && row.OrderId == order.Id && row.ProductId == request.ProductId, token);
        if (existing is not null)
            return existing.Stars == request.Stars && existing.ServiceStars == request.ServiceStars &&
                existing.DeliveryStars == request.DeliveryStars && existing.Comment == comment
                ? Result<PublicWebReview>.Success(Public(existing))
                : Result<PublicWebReview>.Failure(Error.Conflict("تم تسجيل تقييم لهذا الطلب والبند.", "web_review_exists"));

        if (request.ProductId is int product && !await HasUnreturnedProductAsync(branch, order.Id, product, token))
            return Result<PublicWebReview>.Failure(Ineligible);

        var review = new WebReview
        {
            BranchId = branch, OrderId = order.Id, ProductId = request.ProductId, Stars = request.Stars,
            ServiceStars = request.ServiceStars, DeliveryStars = request.DeliveryStars, Comment = comment, CreatedAtUtc = clock.UtcNow,
        };
        db.WebReviews.Add(review);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return Result<PublicWebReview>.Success(Public(review));
    }

    public async Task<Result<WebReviewPage>> ProductAsync(int branch, long listing, long? before, CancellationToken token)
    {
        var product = await db.WebListings.AsNoTracking().Where(row => row.BranchId == branch && row.Id == listing)
            .Select(row => (int?)row.ProductId).SingleOrDefaultAsync(token);
        return product is null ? Result<WebReviewPage>.Failure(WebReviewAccess.Missing) :
            Result<WebReviewPage>.Success(await PublicAsync(branch, product.Value, before, token));
    }

    public async Task<WebReviewPage> PublicAsync(int branch, int? product, long? before, CancellationToken token)
    {
        await using var tx = await db.BeginConsistentReadAsync(token);
        var query = db.WebReviews.AsNoTracking().Where(row => row.BranchId == branch && row.ProductId == product && row.HiddenAtUtc == null);
        var summary = await query.GroupBy(_ => 1).Select(rows => new { Count = rows.Count(), Average = rows.Average(row => (decimal)row.Stars) })
            .SingleOrDefaultAsync(token);
        var rows = await query.Where(row => before == null || row.Id < before).OrderByDescending(row => row.Id).Take(25).ToArrayAsync(token);
        await tx.CommitAsync(token);
        return new(summary?.Count ?? 0, summary?.Average, rows.Select(Public).ToArray());
    }

    public async Task<IReadOnlyList<AdminWebReview>> AdminAsync(int branch, long? before, CancellationToken token)
    {
        var rows = await db.WebReviews.AsNoTracking().Where(row => row.BranchId == branch && (before == null || row.Id < before))
            .OrderByDescending(row => row.Id).Take(50).ToArrayAsync(token);
        return rows.Select(row => new AdminWebReview(Public(row), row.OrderId, row.ProductId, row.HiddenAtUtc, row.HiddenById, row.Reason)).ToArray();
    }

    public async Task<Result> HideAsync(int branch, long id, string reason, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 300 || user.UserId is not int actor)
            return Result.Failure(Error.Validation("سبب الإخفاء مطلوب.", "web_review_reason_required"));
        var source = await db.WebReviews.AsNoTracking().Where(row => row.BranchId == branch && row.Id == id)
            .Select(row => (long?)row.OrderId).SingleOrDefaultAsync(token);
        if (source is null) return Result.Failure(WebReviewAccess.Missing);
        await locks.WebOrdersAsync(branch, [source.Value], token);
        var review = await db.WebReviews.SingleAsync(row => row.BranchId == branch && row.Id == id, token);
        if (review.HiddenAtUtc is not null) return Result.Success();
        review.HiddenAtUtc = clock.UtcNow;
        review.HiddenById = actor;
        review.Reason = reason.Trim();
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    internal static Task<bool> DeliveredAsync(IAppDbContext db, int branch, long id, CancellationToken token) =>
        (from fulfillment in db.WebFulfillments.AsNoTracking()
         join parcel in db.ShippingOrders.AsNoTracking() on fulfillment.ShippingOrderId equals parcel.Id
         where fulfillment.BranchId == branch && fulfillment.OrderId == id && parcel.BranchId == branch &&
             parcel.Status == ShippingStatus.Delivered && parcel.DeliveredAtUtc != null
         select parcel.Id).AnyAsync(token);

    public async Task<Result<IReadOnlyList<int>>> ReviewProductsAsync(int branch, Guid id, WebStoreAccess? owner,
        string? secret, CancellationToken token)
    {
        var order = await access.AuthorizedAsync(branch, id, owner, secret, tracking: false, token);
        if (order is null) return Result<IReadOnlyList<int>>.Failure(WebReviewAccess.Missing);
        if (!await DeliveredAsync(db, branch, order.Id, token)) return Result<IReadOnlyList<int>>.Failure(Ineligible);
        return Result<IReadOnlyList<int>>.Success(await UnreturnedProducts(branch, order.Id).Distinct().OrderBy(product => product).ToArrayAsync(token));
    }

    private Task<bool> HasUnreturnedProductAsync(int branch, long id, int product, CancellationToken token) =>
        UnreturnedProducts(branch, id).AnyAsync(candidate => candidate == product, token);

    private IQueryable<int> UnreturnedProducts(int branch, long id) =>
        from fulfillment in db.WebFulfillments.AsNoTracking()
         join line in db.WebFulfillmentLines.AsNoTracking() on fulfillment.Id equals line.FulfillmentId
         join variant in db.ProductVariants.IgnoreQueryFilters().AsNoTracking() on line.VariantId equals variant.Id
         where fulfillment.BranchId == branch && fulfillment.OrderId == id && line.BranchId == branch &&
             line.Quantity > (db.WebPriceReturns.IgnoreQueryFilters()
                 .Where(returned => returned.PriceLineId == line.PriceLineId).Sum(returned => (int?)returned.Quantity) ?? 0)
         select variant.ProductId;

    private static PublicWebReview Public(WebReview row) =>
        new(row.Id, row.Stars, row.ServiceStars, row.DeliveryStars, row.Comment, row.CreatedAtUtc);
}
