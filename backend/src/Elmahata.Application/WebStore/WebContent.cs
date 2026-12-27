using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebPageRequest(
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)] string Slug,
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)] string Title,
    WebPageRule Rule, long? CategoryId, int? BrandId, long? CoverImageId, int TakeCount, int SortOrder, bool IsPublished);

public sealed record WebVideoRequest(
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)] string Url,
    WebVideoPosition Position, int SortOrder, int DurationSeconds, bool IsActive);

public sealed record WebPageCard(long Id, string Slug, string Title, WebPageRule Rule, long? CategoryId, int? BrandId,
    long? CoverImageId, int TakeCount, int SortOrder, bool IsPublished);
public sealed record WebPageDetail(WebPageCard Page, IReadOnlyList<WebCatalogProduct> Products);
public sealed record WebVideoDetails(long Id, string Url, string EmbedUrl, WebVideoPosition Position, int SortOrder, int DurationSeconds, bool IsActive);

public sealed class WebContent(IAppDbContext db, WebCatalogDiscovery catalog, WebProductImages images, ISaveConflictDetector conflicts)
{
    private static readonly Error Missing = Error.NotFound("المحتوى غير موجود.", "web_content_not_found");
    private static readonly Error Invalid = Error.Validation("بيانات المحتوى غير صالحة.", "web_content_invalid");

    public async Task<IReadOnlyList<WebPageCard>> PagesAsync(int branch, bool published, CancellationToken token)
    {
        var rows = await db.WebPages.AsNoTracking().Where(row => row.BranchId == branch && (!published || row.IsPublished))
            .OrderBy(row => row.SortOrder).ThenBy(row => row.Id).Take(100).ToListAsync(token);
        long[] ids = rows.Select(row => row.CoverImageId).OfType<long>().Distinct().ToArray();
        var available = published && ids.Length > 0 ? await images.PublicImages(branch).Where(row => ids.Contains(row.Id))
            .Select(row => row.Id).ToArrayAsync(token) : [];
        var covers = available.ToHashSet();
        return rows.Select(row => Card(row) with
        {
            CoverImageId = !published || row.CoverImageId is long id && covers.Contains(id) ? row.CoverImageId : null,
        }).ToArray();
    }

    public async Task<Result<WebPageDetail>> PageAsync(int branch, string slug, int salesDays, CancellationToken token)
    {
        string? normalized = WebCatalogSlug.Normalize(slug);
        var page = await db.WebPages.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == branch && row.IsPublished && row.Slug == normalized, token);
        if (page is null) return Result<WebPageDetail>.Failure(Missing);
        var result = await catalog.SearchAsync(branch, new WebDiscoveryQuery
        {
            CategoryId = page.CategoryId, BrandId = page.BrandId, PageSize = page.TakeCount, SalesDays = salesDays,
            Sort = page.Rule switch
            {
                WebPageRule.Cheapest => WebCatalogSort.PriceAscending,
                WebPageRule.BestSelling => WebCatalogSort.BestSelling,
                _ => WebCatalogSort.Featured,
            },
        }, token);
        if (result.IsFailure) return Result<WebPageDetail>.Failure(result.Error);
        var card = Card(page);
        if (card.CoverImageId is long cover && !await images.PublicImages(branch).AnyAsync(row => row.Id == cover, token))
            card = card with { CoverImageId = null };
        return Result<WebPageDetail>.Success(new(card, result.Value.Items));
    }

    public async Task<Result<WebPageCard>> SavePageAsync(int branch, long? id, WebPageRequest request, CancellationToken token)
    {
        string? slug = WebCatalogSlug.Normalize(request.Slug);
        string title = request.Title.Trim();
        if (slug is null || title.Length is 0 or > 200 || !Enum.IsDefined(request.Rule) ||
            request.TakeCount is < 1 or > 50 || request.SortOrder < 0 ||
            (request.CategoryId is long category && !await db.WebCategories.AnyAsync(row => row.BranchId == branch && row.Id == category && row.IsActive, token)) ||
            (request.BrandId is int brand && !await db.Brands.AnyAsync(row => row.Id == brand && row.IsActive, token)) ||
            (request.CoverImageId is long cover && !await images.PublicImages(branch).AnyAsync(row => row.Id == cover, token)))
            return Result<WebPageCard>.Failure(Invalid);

        var page = id.HasValue ? await db.WebPages.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token) :
            new WebPage { BranchId = branch };
        if (page is null) return Result<WebPageCard>.Failure(Missing);
        page.Slug = slug;
        page.Title = title;
        page.CategoryId = request.CategoryId;
        page.BrandId = request.BrandId;
        page.CoverImageId = request.CoverImageId;
        page.Rule = request.Rule;
        page.TakeCount = request.TakeCount;
        page.SortOrder = request.SortOrder;
        page.IsPublished = request.IsPublished;
        if (!id.HasValue) db.WebPages.Add(page);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException e) when (conflicts.Detect(e) == SaveConflict.DuplicateValue)
        {
            return Result<WebPageCard>.Failure(Error.Conflict("اسم الرابط مستخدم.", "web_page_slug_used"));
        }
        return Result<WebPageCard>.Success(Card(page));
    }

    public async Task<IReadOnlyList<WebVideoDetails>> VideosAsync(int branch, bool active, WebVideoPosition? position, CancellationToken token)
    {
        var rows = await db.WebVideos.AsNoTracking().Where(row => row.BranchId == branch && (!active || row.IsActive) &&
             (position == null || row.Position == position.Value)).OrderBy(row => row.Position).ThenBy(row => row.SortOrder)
            .ThenBy(row => row.Id).Take(100).ToArrayAsync(token);
        // A URL is generated only from a validated identifier, even if a legacy
        // or externally maintained row contains unexpected data.
        return rows.Where(row => WebYouTube.IsVideoId(row.YouTubeId)).Select(Video).ToArray();
    }

    public async Task<Result<WebVideoDetails>> SaveVideoAsync(int branch, long? id, WebVideoRequest request, CancellationToken token)
    {
        string? videoId = WebYouTube.VideoId(request.Url);
        if (videoId is null || !Enum.IsDefined(request.Position) || request.SortOrder < 0 || request.DurationSeconds is < 1 or > 600)
            return Result<WebVideoDetails>.Failure(Invalid);
        var video = id.HasValue ? await db.WebVideos.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token) :
            new WebVideo { BranchId = branch };
        if (video is null) return Result<WebVideoDetails>.Failure(Missing);
        video.YouTubeId = videoId;
        video.Position = request.Position;
        video.SortOrder = request.SortOrder;
        video.DurationSeconds = request.DurationSeconds;
        video.IsActive = request.IsActive;
        if (!id.HasValue) db.WebVideos.Add(video);
        await db.SaveChangesAsync(token);
        return Result<WebVideoDetails>.Success(Video(video));
    }

    public async Task<Result> DeletePageAsync(int branch, long id, CancellationToken token)
    {
        var page = await db.WebPages.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token);
        if (page is null) return Result.Failure(Missing);
        db.WebPages.Remove(page);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    public async Task<Result> DeleteVideoAsync(int branch, long id, CancellationToken token)
    {
        var video = await db.WebVideos.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token);
        if (video is null) return Result.Failure(Missing);
        db.WebVideos.Remove(video);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private static WebPageCard Card(WebPage row) => new(row.Id, row.Slug, row.Title, row.Rule, row.CategoryId, row.BrandId,
        row.CoverImageId, row.TakeCount, row.SortOrder, row.IsPublished);

    private static WebVideoDetails Video(WebVideo row) => new(row.Id, $"https://www.youtube.com/watch?v={row.YouTubeId}",
        $"https://www.youtube-nocookie.com/embed/{row.YouTubeId}", row.Position, row.SortOrder, row.DurationSeconds, row.IsActive);
}

public static class WebYouTube
{
    public static string? VideoId(string? url)
    {
        if (url is not { Length: > 0 and <= 300 } || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0) return null;

        var path = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id = null;
        if (uri.Host == "youtu.be" && path.Length == 1) id = path[0];
        if (uri.Host is "youtube.com" or "www.youtube.com" or "m.youtube.com")
        {
            if (path is ["embed" or "shorts", var candidate]) id = candidate;
            if (path is ["watch"])
            {
                var values = uri.Query.TrimStart('?').Split('&').Where(pair => pair.StartsWith("v=", StringComparison.Ordinal)).ToArray();
                if (values.Length == 1) id = values[0][2..];
            }
        }
        return IsVideoId(id) ? id : null;
    }

    internal static bool IsVideoId(string? id) =>
        id is { Length: 11 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
