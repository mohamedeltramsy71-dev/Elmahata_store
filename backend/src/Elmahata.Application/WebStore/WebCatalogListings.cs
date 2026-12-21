using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Sales;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebCatalogListings(IAppDbContext db, IClock clock, CashierStockReader stock,
    IActivityLogger activity, ICurrentUser actor)
{
    private static readonly Error Ineligible = Error.Validation(
        "اختر متغيرات نشطة تابعة للمنتج ولها شراء معتمد في الفرع.", "web_listing_variant_ineligible");

    public async Task<PagedResult<WebPublicationCandidate>> CandidatesAsync(int branch, WebCatalogPage page, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var eligible = Eligible(branch);
        var products = db.Products.AsNoTracking().Where(product => product.IsActive &&
            eligible.Any(variant => variant.ProductId == product.Id));
        var total = await products.CountAsync(token);
        var rows = await products.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Skip((page.Page - 1) * page.PageSize).Take(page.PageSize)
            .Select(row => new { row.Id, row.Name }).ToListAsync(token);
        var ids = rows.Select(row => row.Id).ToArray();
        var variants = await eligible.Where(row => ids.Contains(row.ProductId))
            .OrderBy(row => row.DisplayName).ThenBy(row => row.Id)
            .Select(row => new Option(row.ProductId, row.Id, row.DisplayName, row.Product.IsSerialTracked)).ToListAsync(token);
        var availability = await stock.AvailableAsync(branch, variants.ToDictionary(row => row.Id, row => row.SerialTracked), token);
        var byProduct = variants.ToLookup(row => row.GroupId);
        var result = rows.Select(row => new WebPublicationCandidate(row.Id, row.Name,
            byProduct[row.Id].Select(variant => ToVariant(variant, availability)).ToArray())).ToArray();
        await transaction.CommitAsync(token);
        return new(result, page.Page, page.PageSize, total);
    }

    public async Task<PagedResult<WebListingDetails>> ListAsync(int branch, WebCatalogPage page, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var query = Listings(branch, page.CategoryId).AsNoTracking();
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(row => row.Title).ThenBy(row => row.Id)
            .Skip((page.Page - 1) * page.PageSize).Take(page.PageSize).Include(row => row.Variants).ToListAsync(token);
        await transaction.CommitAsync(token);
        return new(rows.Select(Details).ToArray(), page.Page, page.PageSize, total);
    }

    public async Task<PagedResult<WebCatalogProduct>> PublishedAsync(int branch, WebCatalogPage page, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var eligible = Eligible(branch);
        var published = Listings(branch, page.CategoryId).AsNoTracking().Where(row => row.PublishedAtUtc != null &&
            row.HiddenAtUtc == null && row.Category.IsActive && row.Product.IsActive &&
            row.Variants.Any(item => item.IsVisible && eligible.Any(variant => variant.Id == item.VariantId)));
        var total = await published.CountAsync(token);
        var rows = await published.OrderBy(row => row.Title).ThenBy(row => row.Id)
            .Skip((page.Page - 1) * page.PageSize).Take(page.PageSize)
            .Select(row => new { row.Id, row.Slug, row.Title, row.Description, row.CategoryId }).ToListAsync(token);
        var ids = rows.Select(row => row.Id).ToArray();
        var options = await (from item in db.WebListingVariants.AsNoTracking()
                             join variant in eligible on item.VariantId equals variant.Id
                             where item.BranchId == branch && ids.Contains(item.ListingId) && item.IsVisible
                             orderby item.SortOrder, item.Id
                             select new Option(item.ListingId, variant.Id, variant.DisplayName, variant.Product.IsSerialTracked))
            .ToListAsync(token);
        var stockByVariant = await stock.AvailableAsync(branch, options.DistinctBy(row => row.Id)
            .ToDictionary(row => row.Id, row => row.SerialTracked), token);
        var byListing = options.ToLookup(row => row.GroupId);
        var products = rows.Select(row => new WebCatalogProduct(row.Id, row.Slug, row.Title, row.Description,
            row.CategoryId, byListing[row.Id].Select(option => ToVariant(option, stockByVariant)).ToArray())).ToArray();
        await transaction.CommitAsync(token);
        return new(products, page.Page, page.PageSize, total);
    }

    public async Task<Result<WebListingDetails>> SaveAsync(int branch, long? id, WebListingRequest request, CancellationToken token)
    {
        var slug = WebCatalogSlug.Normalize(request.Slug);
        var title = request.Title.Trim();
        var variantIds = request.VariantIds.Distinct().ToArray();
        if (slug is null || title.Length == 0 || variantIds.Length is 0 or > 100 || variantIds.Length != request.VariantIds.Count)
        {
            return Result<WebListingDetails>.Failure(Error.Validation("أدخل عنوانًا ومسارًا صالحين ومتغيرات فريدة."));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var listings = Listings(branch);
        var listing = id is long key ? await listings.Include(row => row.Variants).SingleOrDefaultAsync(row => row.Id == key, token)
            : new WebListing { BranchId = branch, ProductId = request.ProductId };
        if (listing is null)
        {
            return Result<WebListingDetails>.Failure(NotFound());
        }

        if (listing.ProductId != request.ProductId || !await HasEligibleVariantsAsync(branch, request.ProductId, variantIds, token))
        {
            return Result<WebListingDetails>.Failure(Ineligible);
        }

        if (!await CategoryActiveAsync(branch, request.CategoryId, token))
        {
            return Result<WebListingDetails>.Failure(Error.Validation("اختر قسم متجر نشطًا.", "web_listing_category_invalid"));
        }

        if (await listings.AnyAsync(row => row.Id != listing.Id && (row.Slug == slug || row.ProductId == request.ProductId), token))
        {
            return Result<WebListingDetails>.Failure(Error.Conflict("مسار العرض أو المنتج مستخدم بالفعل.", "web_listing_exists"));
        }

        listing.Slug = slug;
        listing.Title = title;
        listing.Description = request.Description?.Trim();
        listing.CategoryId = request.CategoryId;
        var entries = listing.Variants.ToDictionary(row => row.VariantId);
        foreach (var row in entries.Values)
        {
            row.IsVisible = false;
        }

        for (int index = 0; index < variantIds.Length; index++)
        {
            var variantId = variantIds[index];
            if (!entries.TryGetValue(variantId, out var row))
            {
                row = new WebListingVariant { BranchId = branch, VariantId = variantId };
                listing.Variants.Add(row);
            }

            row.IsVisible = true;
            row.SortOrder = index;
        }

        if (id is null)
        {
            db.WebListings.Add(listing);
        }

        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebListingDetails>.Success(Details(listing));
    }

    public async Task<Result> PublishAsync(int branch, long id, bool visible, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var listing = await Listings(branch).Include(row => row.Variants).SingleOrDefaultAsync(row => row.Id == id, token);
        if (listing is null)
        {
            return Result.Failure(NotFound());
        }

        var wasVisible = listing.PublishedAtUtc is not null && listing.HiddenAtUtc is null;
        if (visible)
        {
            var variants = listing.Variants.Where(row => row.IsVisible).Select(row => row.VariantId).ToArray();
            if (!await CategoryActiveAsync(branch, listing.CategoryId, token) ||
                !await HasEligibleVariantsAsync(branch, listing.ProductId, variants, token))
            {
                return Result.Failure(Error.Conflict("يتطلب النشر قسمًا نشطًا ومتغيرات لها شراء معتمد.", "web_listing_not_publishable"));
            }

            listing.PublishedAtUtc ??= clock.UtcNow;
            listing.HiddenAtUtc = null;
        }
        else if (listing.PublishedAtUtc is not null)
        {
            listing.HiddenAtUtc ??= clock.UtcNow;
        }

        if (wasVisible != visible)
        {
            activity.Add(new ActivityEntry(visible ? ActivityActions.WebListingPublished : ActivityActions.WebListingHidden,
                ActivityEntityTypes.WebListing, id.ToString(CultureInfo.InvariantCulture))
            {
                Actor = new ActivityActor(actor.UserId, branch),
                NewValues = new { listing.ProductId, listing.PublishedAtUtc, listing.HiddenAtUtc },
            });
        }

        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result.Success();
    }

    private IQueryable<ProductVariant> Eligible(int branch) => db.ProductVariants.AsNoTracking()
        .Where(variant => variant.IsActive && variant.Product.IsActive &&
            db.PurchaseInvoiceLines.Any(line => line.VariantId == variant.Id &&
                line.PurchaseInvoice.BranchId == branch && line.PurchaseInvoice.Status == PurchaseInvoiceStatus.Posted));

    private async Task<bool> HasEligibleVariantsAsync(int branch, int product, int[] variants, CancellationToken token) =>
        variants.Length != 0 && await Eligible(branch).CountAsync(row => row.ProductId == product && variants.Contains(row.Id), token)
            == variants.Length;

    private Task<bool> CategoryActiveAsync(int branch, long id, CancellationToken token) =>
        db.WebCategories.AnyAsync(row => row.BranchId == branch && row.Id == id && row.IsActive, token);

    private IQueryable<WebListing> Listings(int branch, long? category = null) =>
        db.WebListings.Where(row => row.BranchId == branch && (category == null || row.CategoryId == category));

    private static WebListingDetails Details(WebListing row) => new(row.Id, row.ProductId, row.CategoryId, row.Slug,
        row.Title, row.Description, row.PublishedAtUtc, row.HiddenAtUtc, row.Variants.Where(item => item.IsVisible)
            .OrderBy(item => item.SortOrder).Select(item => item.VariantId).ToArray());

    private static WebCatalogVariant ToVariant(Option row, IReadOnlyDictionary<int, int> available) =>
        new(row.Id, row.Name, available.GetValueOrDefault(row.Id) > 0);

    private static Error NotFound() => Error.NotFound("عرض المتجر غير موجود.", "web_listing_not_found");
    private sealed record Option(long GroupId, int Id, string Name, bool SerialTracked);
}
