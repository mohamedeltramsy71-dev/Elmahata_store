using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Sales;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.WebStore;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebCatalogDiscovery(IAppDbContext db, WebCatalogListings listings, WebProductImages images,
    CashierStockReader stock, WebCartPricing pricing, IClock clock)
{
    public async Task<Result<PagedResult<WebCatalogProduct>>> SearchAsync(int branch, WebDiscoveryQuery request,
        CancellationToken token)
    {
        if (!Enum.IsDefined(request.Sort) || request.MinPrice < 0 || request.MaxPrice < 0 ||
            request.MinPrice > request.MaxPrice || request.BrandId <= 0 || request.CategoryId <= 0 || request.SalesDays is < 1 or > 365)
        {
            return Result<PagedResult<WebCatalogProduct>>.Failure(Error.Validation("تحقق من نطاق السعر وفلاتر البحث والترتيب."));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var query = listings.PublishedListings(branch, request.CategoryId);
        if (request.BrandId is int brand)
        {
            query = query.Where(row => row.Product.BrandId == brand && row.Product.Brand != null && row.Product.Brand.IsActive);
        }

        int skip = (request.Page - 1) * request.PageSize;
        bool priceFilter = request.MinPrice != null || request.MaxPrice != null ||
            request.Sort is WebCatalogSort.PriceAscending or WebCatalogSort.PriceDescending;
        if (string.IsNullOrWhiteSpace(request.Q) && !priceFilter)
        {
            var count = await query.CountAsync(token);
            var sorted = request.Sort switch
            {
                WebCatalogSort.Featured => query.OrderBy(row => row.FeaturedRank ?? int.MaxValue).ThenBy(row => row.Id),
                WebCatalogSort.BestSelling => OrderBySales(query, branch, request.SalesDays),
                _ => query.OrderBy(row => row.Title).ThenBy(row => row.Id),
            };
            var rows = await Project(sorted.Skip(skip).Take(request.PageSize)).ToArrayAsync(token);
            var cards = await LoadAsync(branch, rows, false, token);
            await transaction.CommitAsync(token);
            return Result<PagedResult<WebCatalogProduct>>.Success(new(cards, request.Page, request.PageSize, count));
        }

        var found = Rank(await ProjectSearch(query).ToListAsync(token), request.Q);
        var ranking = request.Sort == WebCatalogSort.BestSelling
            ? await SalesScores(branch, clock.UtcNow.AddDays(-request.SalesDays)).ToDictionaryAsync(row => row.ListingId, row => row.Net, token)
            : null;
        var ordered = ranking is null ? Order(found, request.Sort) :
            found.OrderByDescending(item => ranking.GetValueOrDefault(item.Row.Id)).ThenBy(item => item.Row.Id);
        var total = found.Count;
        IReadOnlyList<WebCatalogProduct> page;
        if (priceFilter)
        {
            var candidateIds = ordered.Select(item => item.Row.Id).ToArray();
            var options = await LoadOptionsAsync(branch, candidateIds, token);
            var prices = await pricing.CatalogPricesAsync(branch, options.Select(item => item.Id).Distinct().ToArray(), token);
            var matchingOptions = options.Where(item => prices.TryGetValue(item.Id, out var price) &&
                (request.MinPrice == null || price.UnitPrice >= request.MinPrice) &&
                (request.MaxPrice == null || price.UnitPrice <= request.MaxPrice)).ToLookup(item => item.ListingId);
            var fromPrices = matchingOptions.ToDictionary(group => group.Key, group => group.Min(item => prices[item.Id].UnitPrice));
            var filtered = candidateIds.Where(fromPrices.ContainsKey).ToArray();
            total = filtered.Length;
            var sorted = request.Sort switch
            {
                WebCatalogSort.PriceAscending => filtered.OrderBy(id => fromPrices[id]).ThenBy(id => id),
                WebCatalogSort.PriceDescending => filtered.OrderByDescending(id => fromPrices[id]).ThenBy(id => id),
                _ => filtered.AsEnumerable(),
            };
            var pageIds = sorted.Skip(skip).Take(request.PageSize).ToArray();
            var pageRows = await LoadPageRowsAsync(query, pageIds, token);
            var pageOptions = pageIds.SelectMany(id => matchingOptions[id]).ToArray();
            page = await LoadCardsAsync(branch, pageRows, pageOptions, prices, false, token);
        }
        else
        {
            var pageIds = ordered.Skip(skip).Take(request.PageSize).Select(item => item.Row.Id).ToArray();
            var pageRows = await LoadPageRowsAsync(query, pageIds, token);
            page = await LoadAsync(branch, pageRows, false, token);
        }

        await transaction.CommitAsync(token);
        return Result<PagedResult<WebCatalogProduct>>.Success(new(page, request.Page, request.PageSize, total));
    }

    public async Task<Result<WebCatalogProductDetail>> DetailAsync(int branch, string slug, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var normalized = WebCatalogSlug.Normalize(slug);
        var listing = normalized is null ? null : await Project(listings.PublishedListings(branch)
            .Where(row => row.Slug == normalized)).SingleOrDefaultAsync(token);
        if (listing is null)
        {
            return Result<WebCatalogProductDetail>.Failure(NotFound);
        }

        var card = (await LoadAsync(branch, [listing], true, token)).Single();
        var media = await images.ListAsync(branch, listing.Id, publicOnly: true, token);
        await transaction.CommitAsync(token);
        return Result<WebCatalogProductDetail>.Success(new(card, media));
    }

    public async Task<Result<WebCatalogSuggestions>> SuggestionsAsync(int branch, WebSuggestionQuery request, CancellationToken token)
    {
        if (request.ListingId <= 0 || request.ExcludeListingIds.Length > 100 || request.ExcludeListingIds.Any(id => id <= 0))
        {
            return Result<WebCatalogSuggestions>.Failure(Error.Validation("تحقق من المنتجات المستبعدة من المقترحات."));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var query = listings.PublishedListings(branch);
        IReadOnlyList<WebSearchSuggestion> matches = [];
        IReadOnlyList<WebCatalogProduct> related = [];
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var found = await ProjectSearch(query).ToListAsync(token);
            matches = Order(Rank(found, request.Q), WebCatalogSort.Relevance).Take(request.Take)
                .Select(item => new WebSearchSuggestion(item.Row.Id, item.Row.Slug, item.Row.Title)).ToArray();
        }

        if (request.ListingId is long id)
        {
            var source = await Project(query.Where(row => row.Id == id)).SingleOrDefaultAsync(token);
            if (source is null)
            {
                return Result<WebCatalogSuggestions>.Failure(NotFound);
            }

            related = await LoadRelatedAsync(branch, query, source, request, token);
        }

        await transaction.CommitAsync(token);
        return Result<WebCatalogSuggestions>.Success(new(matches, related));
    }

    private async Task<IReadOnlyList<WebCatalogProduct>> LoadRelatedAsync(int branch, IQueryable<WebListing> query,
        Candidate source, WebSuggestionQuery request, CancellationToken token)
    {
        int batchSize = Math.Max(16, request.Take);
        var candidates = query.Where(row => row.Id != source.Id && !request.ExcludeListingIds.Contains(row.Id) &&
            (row.CategoryId == source.CategoryId || (source.BrandId != null && row.Product.BrandId == source.BrandId)));
        var related = new List<WebCatalogProduct>(request.Take);
        Candidate? last = null;

        while (related.Count < request.Take)
        {
            var window = candidates;
            if (last is not null)
            {
                bool wasSameCategory = last.CategoryId == source.CategoryId;
                int lastRank = last.FeaturedRank ?? int.MaxValue;
                long lastId = last.Id;
                window = window.Where(row =>
                    (wasSameCategory && row.CategoryId != source.CategoryId) ||
                    ((row.CategoryId == source.CategoryId) == wasSameCategory &&
                     ((row.FeaturedRank ?? int.MaxValue) > lastRank ||
                      ((row.FeaturedRank ?? int.MaxValue) == lastRank && row.Id > lastId))));
            }

            var batch = await Project(window.OrderByDescending(row => row.CategoryId == source.CategoryId)
                .ThenBy(row => row.FeaturedRank ?? int.MaxValue).ThenBy(row => row.Id).Take(batchSize)).ToArrayAsync(token);
            if (batch.Length == 0) break;

            var cards = await LoadAsync(branch, batch, false, token);
            related.AddRange(cards.Where(card => card.Variants.Any(variant => variant.Available))
                .Take(request.Take - related.Count));
            if (batch.Length < batchSize) break;
            last = batch[^1];
        }

        return related;
    }

    private IOrderedQueryable<WebListing> OrderBySales(IQueryable<WebListing> query, int branch, int salesDays)
    {
        var scores = SalesScores(branch, clock.UtcNow.AddDays(-salesDays));
        return query.OrderByDescending(row => scores.Where(score => score.ListingId == row.Id)
            .Select(score => score.Net).FirstOrDefault()).ThenBy(row => row.Id);
    }

    private IQueryable<SaleScore> SalesScores(int branch, DateTime periodStart)
    {
        var delivered = from fulfillment in db.WebFulfillments.AsNoTracking()
                        join parcel in db.ShippingOrders.AsNoTracking() on fulfillment.ShippingOrderId equals parcel.Id
                        join line in db.WebFulfillmentLines.AsNoTracking() on fulfillment.Id equals line.FulfillmentId
                        join snapshot in db.WebOrderLineSnapshots.AsNoTracking() on line.PriceLineId equals snapshot.PriceLineId
                        join option in db.WebListingVariants.AsNoTracking() on snapshot.ListingVariantId equals option.Id
                        where fulfillment.BranchId == branch && parcel.BranchId == branch && line.BranchId == branch &&
                            snapshot.BranchId == branch && option.BranchId == branch && parcel.Status == ShippingStatus.Delivered &&
                            parcel.DeliveredAtUtc >= periodStart
                        select new { option.ListingId, line.PriceLineId, line.Quantity };
        var additions = delivered.Select(row => new { row.ListingId, Quantity = (long)row.Quantity });
        var deductions = from row in delivered
                         join correction in db.WebPriceReturns.IgnoreQueryFilters() on row.PriceLineId equals correction.PriceLineId
                         select new { row.ListingId, Quantity = -(long)correction.Quantity };
        return additions.Concat(deductions).GroupBy(row => row.ListingId)
            .Select(group => new SaleScore { ListingId = group.Key, Net = group.Sum(row => row.Quantity) });
    }

    private sealed class SaleScore
    {
        public long ListingId { get; init; }
        public long Net { get; init; }
    }

    private static IQueryable<Candidate> Project(IQueryable<WebListing> query) =>
        query.Select(row => new Candidate(row.Id, row.Slug, row.Title,
            row.Description, row.CategoryId,
            row.Product.Brand != null && row.Product.Brand.IsActive ? row.Product.BrandId : null,
            row.Product.Brand != null && row.Product.Brand.IsActive ? row.Product.Brand.Name : null, row.FeaturedRank));

    private static IQueryable<SearchCandidate> ProjectSearch(IQueryable<WebListing> query) =>
        query.Select(row => new SearchCandidate(row.Id, row.Slug, row.Title,
            row.Category.Name, row.Product.Name, row.FeaturedRank));

    private static async Task<Candidate[]> LoadPageRowsAsync(IQueryable<WebListing> query, long[] pageIds,
        CancellationToken token)
    {
        if (pageIds.Length == 0) return [];

        var rows = await Project(query.Where(row => pageIds.Contains(row.Id))).ToDictionaryAsync(row => row.Id, token);
        return pageIds.Select(id => rows[id]).ToArray();
    }

    private async Task<WebCatalogProduct[]> LoadAsync(int branch, IReadOnlyList<Candidate> rows, bool withAttributes,
        CancellationToken token)
    {
        var options = await LoadOptionsAsync(branch, rows.Select(row => row.Id).ToArray(), token);
        var prices = await pricing.CatalogPricesAsync(branch, options.Select(item => item.Id).Distinct().ToArray(), token);
        return await LoadCardsAsync(branch, rows, options, prices, withAttributes, token);
    }

    private async Task<List<CatalogOption>> LoadOptionsAsync(int branch, long[] ids, CancellationToken token)
    {
        if (ids.Length == 0) return [];
        var eligible = listings.Eligible(branch);
        return await (from item in db.WebListingVariants.AsNoTracking()
                      join variant in eligible on item.VariantId equals variant.Id
                      where item.BranchId == branch && item.IsVisible && ids.Contains(item.ListingId)
                      orderby item.SortOrder, item.Id
                      select new CatalogOption(item.ListingId, item.Id, variant.Id, variant.DisplayName,
                          variant.Product.IsSerialTracked)).ToListAsync(token);
    }

    private async Task<WebCatalogProduct[]> LoadCardsAsync(int branch, IReadOnlyList<Candidate> rows,
        IReadOnlyList<CatalogOption> options, IReadOnlyDictionary<int, WebCartPricing.CatalogDisplayPrice> prices, bool withAttributes,
        CancellationToken token)
    {
        if (rows.Count == 0) return [];

        var ids = rows.Select(row => row.Id).ToArray();
        var variants = options.DistinctBy(row => row.Id).ToDictionary(row => row.Id, row => row.IsSerialTracked);
        var variantIds = variants.Keys.ToArray();
        var availability = await stock.AvailableAsync(branch, variants, token);
        var attributes = withAttributes
            ? (await db.ProductVariantValues.AsNoTracking().Where(row => variantIds.Contains(row.VariantId))
                .OrderBy(row => row.Attribute.DisplayOrder).ThenBy(row => row.AttributeId)
                .Select(row => new { row.VariantId, row.Attribute.Name, row.Value.Value }).ToListAsync(token))
                .ToLookup(row => row.VariantId, row => new WebCatalogAttribute(row.Name, row.Value))
            : null;
        var coverRows = await images.PublicImages(branch).Where(row => ids.Contains(row.ListingId))
            .OrderByDescending(row => row.IsCover && row.ListingVariantId == null).ThenByDescending(row => row.IsCover)
            .ThenBy(row => row.SortOrder).ThenBy(row => row.Id).Select(row => new { row.ListingId, row.Id }).ToListAsync(token);
        var covers = coverRows.GroupBy(row => row.ListingId).ToDictionary(group => group.Key, group => group.First().Id);
        var lookup = options.ToLookup(item => item.ListingId);
        return rows.Select(row =>
        {
            var choices = lookup[row.Id].Where(item => prices.ContainsKey(item.Id)).Select(item =>
                new WebCatalogVariant(item.Id, item.DisplayName, availability.GetValueOrDefault(item.Id) > 0)
                {
                    ListingVariantId = item.ListingVariantId, BasePrice = prices[item.Id].BasePrice, UnitPrice = prices[item.Id].UnitPrice,
                    Attributes = attributes?[item.Id].ToArray() ?? [],
                }).ToArray();
            return new WebCatalogProduct(row.Id, row.Slug, row.Title, row.Description, row.CategoryId, choices)
            {
                BrandId = row.BrandId, BrandName = row.BrandName, FromPrice = choices.Min(item => item.UnitPrice),
                CoverImageId = covers.TryGetValue(row.Id, out var cover) ? cover : null,
            };
        }).ToArray();
    }

    private static List<Match> Rank(IReadOnlyList<SearchCandidate> rows, string? query)
    {
        var normalized = SearchNormalizer.Normalize(query ?? string.Empty);
        if (normalized.Length == 0) return rows.Select(row => new Match(row, 0)).ToList();

        var parts = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var exact = Matches(rows, normalized, parts, false);
        return exact.Count != 0 ? exact : Matches(rows, normalized, parts, true);
    }

    private static List<Match> Matches(IEnumerable<SearchCandidate> rows, string query, string[] parts, bool fuzzy) => rows
        .Select(row => new { Row = row, Score = WebSearchMatching.Score(query, parts, row.Title, row.ProductName, row.CategoryName, fuzzy) })
        .Where(item => item.Score != null).Select(item => new Match(item.Row, item.Score!.Value)).ToList();

    private static IOrderedEnumerable<Match> Order(IEnumerable<Match> rows, WebCatalogSort sort) => sort switch
    {
        WebCatalogSort.Featured => rows.OrderBy(item => item.Row.FeaturedRank ?? int.MaxValue).ThenBy(item => item.Score).ThenBy(item => item.Row.Id),
        WebCatalogSort.BestSelling => rows.OrderBy(item => item.Row.Id),
        _ => rows.OrderBy(item => item.Score).ThenBy(item => item.Row.Title, StringComparer.Ordinal).ThenBy(item => item.Row.Id),
    };

    private static readonly Error NotFound = Error.NotFound("منتج المتجر غير موجود.", "web_product_not_found");
    private sealed record Candidate(long Id, string Slug, string Title, string? Description, long CategoryId,
        int? BrandId, string? BrandName, int? FeaturedRank);
    private sealed record SearchCandidate(long Id, string Slug, string Title, string CategoryName,
        string ProductName, int? FeaturedRank);
    private sealed record CatalogOption(long ListingId, long ListingVariantId, int Id, string DisplayName, bool IsSerialTracked);
    private sealed record Match(SearchCandidate Row, int Score);
}
