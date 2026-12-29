using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebFavorites(IAppDbContext db, IClock clock, WebBranchScope scope, WebCatalogListings catalog)
{
    public async Task<IReadOnlyList<WebFavoriteDetails>> ReadAsync(WebStoreAccess owner, CancellationToken token) =>
        await Ordered(Visible(owner)).Select(row => new WebFavoriteDetails(row.ListingId, row.Slug, row.Title, row.CreatedAtUtc))
            .ToListAsync(token);

    public async Task<Result<WebFavoritePage>> PageAsync(WebStoreAccess owner, int pageSize, DateTimeOffset? beforeCreatedAtUtc,
        long? beforeId, CancellationToken token)
    {
        if (pageSize is < 1 or > 100 || beforeId is <= 0 || beforeCreatedAtUtc.HasValue != beforeId.HasValue)
        {
            return Result<WebFavoritePage>.Failure(Error.Validation("تحقق من حجم الصفحة ومؤشر المفضلة.", "web_favorites_page_invalid"));
        }

        var query = Visible(owner);
        if (beforeCreatedAtUtc is { } before && beforeId is long id)
        {
            var cutoff = before.UtcDateTime;
            query = query.Where(row => row.CreatedAtUtc < cutoff || (row.CreatedAtUtc == cutoff && row.Id < id));
        }

        var rows = await Ordered(query).Take(pageSize + 1).ToListAsync(token);
        var items = rows.Take(pageSize).Select(row => new WebFavoriteDetails(row.ListingId, row.Slug, row.Title, row.CreatedAtUtc)).ToArray();
        WebFavoriteCursor? next = null;
        if (rows.Count > pageSize)
        {
            var last = rows[pageSize - 1];
            next = new(new DateTimeOffset(DateTime.SpecifyKind(last.CreatedAtUtc, DateTimeKind.Utc)), last.Id);
        }

        return Result<WebFavoritePage>.Success(new(items, next));
    }

    public async Task<Result> AddAsync(WebStoreAccess owner, long listingId, CancellationToken token)
    {
        var owned = Owned(owner);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        if (!await catalog.PublishedListings(owner.BranchId).AnyAsync(row => row.Id == listingId, token))
        {
            return Result.Failure(Error.NotFound("صنف المتجر غير متاح.", "web_listing_not_found"));
        }

        if (!await owned.AnyAsync(row => row.ListingId == listingId, token))
        {
            db.WebFavorites.Add(new WebFavorite
            {
                BranchId = owner.BranchId,
                AccountId = (int)owner.PrincipalKey,
                ListingId = listingId,
                CreatedAtUtc = clock.UtcNow,
            });
            await db.SaveChangesAsync(token);
        }

        await transaction.CommitAsync(token);
        return Result.Success();
    }

    public async Task RemoveAsync(WebStoreAccess owner, long listingId, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var favorite = await Owned(owner).SingleOrDefaultAsync(row => row.ListingId == listingId, token);
        if (favorite is not null)
        {
            db.WebFavorites.Remove(favorite);
            await db.SaveChangesAsync(token);
        }

        await transaction.CommitAsync(token);
    }

    private IQueryable<FavoriteRow> Visible(WebStoreAccess owner) =>
        from favorite in Owned(owner).AsNoTracking()
        join listing in catalog.PublishedListings(owner.BranchId) on favorite.ListingId equals listing.Id
        select new FavoriteRow
        {
            Id = favorite.Id, CreatedAtUtc = favorite.CreatedAtUtc,
            ListingId = listing.Id, Slug = listing.Slug, Title = listing.Title,
        };

    private static IOrderedQueryable<FavoriteRow> Ordered(IQueryable<FavoriteRow> query) =>
        query.OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id);

    private sealed class FavoriteRow
    {
        public long Id { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public long ListingId { get; init; }
        public required string Slug { get; init; }
        public required string Title { get; init; }
    }

    private IQueryable<WebFavorite> Owned(WebStoreAccess owner)
    {
        if (!ReferenceEquals(scope.Access, owner) || owner.PrincipalKind != WebPrincipalKind.Customer)
        {
            throw new InvalidOperationException("Favorites require the current store customer account.");
        }

        return db.WebFavorites.Where(row => row.BranchId == owner.BranchId && row.AccountId == (int)owner.PrincipalKey);
    }
}
