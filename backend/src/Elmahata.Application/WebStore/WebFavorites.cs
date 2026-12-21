using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebFavorites(IAppDbContext db, IClock clock, WebBranchScope scope, WebCatalogListings catalog)
{
    public async Task<IReadOnlyList<WebFavoriteDetails>> ReadAsync(WebStoreAccess owner, CancellationToken token) =>
        await (from favorite in Owned(owner).AsNoTracking()
               join listing in catalog.PublishedListings(owner.BranchId) on favorite.ListingId equals listing.Id
               orderby favorite.CreatedAtUtc descending, favorite.Id descending
               select new WebFavoriteDetails(listing.Id, listing.Slug, listing.Title, favorite.CreatedAtUtc))
            .ToListAsync(token);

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

    private IQueryable<WebFavorite> Owned(WebStoreAccess owner)
    {
        if (!ReferenceEquals(scope.Access, owner) || owner.PrincipalKind != WebPrincipalKind.Customer)
        {
            throw new InvalidOperationException("Favorites require the current store customer account.");
        }

        return db.WebFavorites.Where(row => row.BranchId == owner.BranchId && row.AccountId == (int)owner.PrincipalKey);
    }
}
