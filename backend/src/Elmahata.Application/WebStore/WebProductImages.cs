using System.Text.Json.Serialization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebProductImageDetails(long Id, long? ListingVariantId, string? AltText, int SortOrder, bool IsCover,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WebCatalogImageSize>? WebpVariants = null);
public sealed record WebCatalogImageSize(int Width, int Height);
public sealed record WebStoredCatalogImage(Guid ObjectKey, string ContentType, byte[] Bytes);
public sealed record WebEncodedCatalogImage(int Width, int Height, byte[] Bytes);

public interface IWebCatalogImageEncoder
{
    IReadOnlyList<WebEncodedCatalogImage> Encode(byte[] source, CancellationToken token);
}

public sealed class WebProductImages(IAppDbContext db, IClock clock, WebCatalogListings listings, IWebCatalogImageEncoder encoder)
{
    public const int MaxBytes = WebImageValidation.MaxBytes;
    public const string VariantContentType = "image/webp";

    public async Task<IReadOnlyList<WebProductImageDetails>> ListAsync(int branch, long listing, bool publicOnly, CancellationToken token)
    {
        var query = Images(branch, listing).AsNoTracking();
        if (publicOnly)
        {
            return await PublicImages(branch).Where(row => row.ListingId == listing)
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Id)
                .Select(row => new WebProductImageDetails(row.Id, row.ListingVariantId, row.AltText, row.SortOrder, row.IsCover,
                    db.WebCatalogImageContents.Where(content => content.MediaId == row.MediaId &&
                            content.Media.BranchId == branch && content.Media.Purpose == WebMediaPurpose.Catalog)
                        .SelectMany(content => content.Variants)
                        .OrderBy(variant => variant.Width)
                        .Select(variant => new WebCatalogImageSize(variant.Width, variant.Height)).ToList()))
                .ToListAsync(token);
        }

        return await query.OrderBy(row => row.SortOrder).ThenBy(row => row.Id)
            .Select(row => new WebProductImageDetails(row.Id, row.ListingVariantId, row.AltText, row.SortOrder, row.IsCover, null))
            .ToListAsync(token);
    }

    public async Task<Result<WebStoredCatalogImage>> ReadAsync(int branch, long id, bool publicOnly, CancellationToken token,
        int? width = null)
    {
        var content = CatalogContent(branch, id, publicOnly);
        var selection = width is int requestedWidth
            ? Variant(content, requestedWidth).Select(row => new WebStoredCatalogImage(row.ObjectKey, VariantContentType, row.Bytes))
            : content.Select(row => new WebStoredCatalogImage(row.Media.ObjectKey, row.Media.ContentType, row.Bytes));
        var image = await selection.SingleOrDefaultAsync(token);
        return image is null ? Result<WebStoredCatalogImage>.Failure(Missing) : Result<WebStoredCatalogImage>.Success(image);
    }

    public async Task<Result<Guid>> PublicVersionAsync(int branch, long id, CancellationToken token, int? width = null)
    {
        var content = CatalogContent(branch, id, publicOnly: true);
        var selection = width is int requestedWidth
            ? Variant(content, requestedWidth).Select(row => (Guid?)row.ObjectKey)
            : content.Select(row => (Guid?)row.Media.ObjectKey);
        var key = await selection.SingleOrDefaultAsync(token);
        return key is Guid version ? Result<Guid>.Success(version) : Result<Guid>.Failure(Missing);
    }

    private static IQueryable<WebCatalogImageVariant> Variant(IQueryable<WebCatalogImageContent> content, int width) =>
        content.SelectMany(row => row.Variants).Where(row => row.Width == width);

    private IQueryable<WebCatalogImageContent> CatalogContent(int branch, long id, bool publicOnly)
    {
        var images = publicOnly ? PublicImages(branch) : db.WebProductImages.AsNoTracking().Where(row => row.BranchId == branch);
        return from link in images
               join content in db.WebCatalogImageContents.AsNoTracking() on link.MediaId equals content.MediaId
               where link.Id == id && content.Media.BranchId == branch && content.Media.Purpose == WebMediaPurpose.Catalog
               select content;
    }

    public async Task<Result<WebProductImageDetails>> UploadAsync(int branch, long listing, long? variant,
        string? altText, int sortOrder, bool isCover, byte[] bytes, CancellationToken token)
    {
        var contentType = WebImageValidation.Detect(bytes);
        if (contentType is null || !ValidMetadata(altText, sortOrder))
        {
            return Result<WebProductImageDetails>.Failure(Invalid);
        }

        var variants = encoder.Encode(bytes, token);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        if (!await db.WebListings.AnyAsync(row => row.BranchId == branch && row.Id == listing, token) ||
            (variant is long id && !await db.WebListingVariants.AnyAsync(
                row => row.BranchId == branch && row.ListingId == listing && row.Id == id && row.IsVisible, token)))
        {
            return Result<WebProductImageDetails>.Failure(Missing);
        }

        var image = new WebProductImage
        {
            BranchId = branch, ListingId = listing, ListingVariantId = variant,
            AltText = altText?.Trim(), SortOrder = sortOrder,
        };
        await SetCoverAsync(image, isCover, token);
        var media = new WebMedia
        {
            BranchId = branch, Purpose = WebMediaPurpose.Catalog, ObjectKey = Guid.NewGuid(),
            ContentType = contentType, SizeBytes = bytes.Length, UploadedAtUtc = clock.UtcNow,
        };
        db.WebCatalogImageContents.Add(new WebCatalogImageContent
        {
            Media = media,
            Bytes = bytes,
            Variants = variants.Select(row => new WebCatalogImageVariant
            {
                Width = row.Width, Height = row.Height, ObjectKey = Guid.NewGuid(), Bytes = row.Bytes,
            }).ToList(),
        });
        await db.SaveChangesAsync(token);
        image.MediaId = media.Id;
        db.WebProductImages.Add(image);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebProductImageDetails>.Success(Details(image));
    }

    public async Task<Result<WebProductImageDetails>> UpdateAsync(int branch, long listing, long id,
        string? altText, int sortOrder, bool isCover, CancellationToken token)
    {
        if (!ValidMetadata(altText, sortOrder))
        {
            return Result<WebProductImageDetails>.Failure(Invalid);
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var image = await Images(branch, listing).SingleOrDefaultAsync(row => row.Id == id, token);
        if (image is null)
        {
            return Result<WebProductImageDetails>.Failure(Missing);
        }

        if (!isCover && image.IsCover)
        {
            return Result<WebProductImageDetails>.Failure(Error.Conflict("عيّن غلافًا آخر أولًا.", "web_image_cover_required"));
        }

        await SetCoverAsync(image, isCover, token);
        image.AltText = altText?.Trim();
        image.SortOrder = sortOrder;
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebProductImageDetails>.Success(Details(image));
    }

    public async Task<Result> DeleteAsync(int branch, long listingId, long id, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var query = Images(branch, listingId);
        var image = await query.SingleOrDefaultAsync(row => row.Id == id, token);
        if (image is null)
        {
            return Result.Failure(Missing);
        }

        var listing = await db.WebListings.SingleAsync(row => row.BranchId == branch && row.Id == listingId, token);
        if (listing.PublishedAtUtc != null && listing.HiddenAtUtc == null &&
            !await listings.ValidListingImages(branch, listingId).AnyAsync(row => row.Id != id, token))
        {
            return Result.Failure(Error.Conflict("أخفِ العرض أو ارفع صورة بديلة أولًا.", "web_listing_image_required"));
        }

        var content = await db.WebCatalogImageContents.Include(row => row.Media).SingleAsync(row => row.MediaId == image.MediaId, token);
        var pages = await db.WebPages.Where(row => row.BranchId == branch && row.CoverImageId == id).ToListAsync(token);
        foreach (var page in pages) page.CoverImageId = null;
        if (pages.Count > 0) await db.SaveChangesAsync(token);
        db.WebProductImages.Remove(image);
        db.WebCatalogImageContents.Remove(content);
        db.WebMedia.Remove(content.Media);
        await db.SaveChangesAsync(token);
        if (image.IsCover)
        {
            var replacement = await query.Where(row => row.ListingVariantId == image.ListingVariantId)
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Id).FirstOrDefaultAsync(token);
            if (replacement is not null)
            {
                replacement.IsCover = true;
                await db.SaveChangesAsync(token);
            }
        }

        await transaction.CommitAsync(token);
        return Result.Success();
    }

    private async Task SetCoverAsync(WebProductImage image, bool requested, CancellationToken token)
    {
        var old = await Images(image.BranchId, image.ListingId)
            .SingleOrDefaultAsync(row => row.ListingVariantId == image.ListingVariantId && row.IsCover, token);
        if (old is not null && old.Id != image.Id && requested)
        {
            old.IsCover = false;
            await db.SaveChangesAsync(token);
        }

        image.IsCover = requested || old is null;
    }

    internal IQueryable<WebProductImage> PublicImages(int branch)
    {
        var published = listings.PublishedListings(branch);
        var eligible = listings.Eligible(branch);
        return db.WebProductImages.AsNoTracking().Where(row => row.BranchId == branch &&
            published.Any(item => item.Id == row.ListingId) &&
            db.WebCatalogImageContents.Any(content => content.MediaId == row.MediaId &&
                content.Media.Purpose == WebMediaPurpose.Catalog) &&
            (row.ListingVariantId == null || db.WebListingVariants.Any(variant => variant.Id == row.ListingVariantId &&
                variant.BranchId == branch && variant.IsVisible && eligible.Any(option => option.Id == variant.VariantId))));
    }

    private IQueryable<WebProductImage> Images(int branch, long listing) =>
        db.WebProductImages.Where(row => row.BranchId == branch && row.ListingId == listing);

    private static bool ValidMetadata(string? altText, int sortOrder) => altText is not { Length: > 200 } && sortOrder >= 0;

    private static WebProductImageDetails Details(WebProductImage row) =>
        new(row.Id, row.ListingVariantId, row.AltText, row.SortOrder, row.IsCover);

    private static readonly Error Missing = Error.NotFound("الصورة أو العرض غير موجود.", "web_media_not_found");
    private static readonly Error Invalid = Error.Validation(
        "اختر صورة PNG أو JPEG ضمن الحجم والأبعاد المسموح بها وتحقق من وصفها وترتيبها.", "web_image_invalid");
}
