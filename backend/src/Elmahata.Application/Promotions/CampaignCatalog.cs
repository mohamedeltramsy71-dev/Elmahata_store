using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Domain.Common;
using Elmahata.Domain.Promotions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

public sealed class CampaignCatalog(VariantLookupReader variants)
{
    public async Task<PagedResult<CampaignVariant>> SearchAsync(
        PromotionChannel channel, VariantSearchQuery query, string? code, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(code))
        {
            var found = await variants.LookupAsync(code, token);
            IReadOnlyList<CampaignVariant> items = found is null || query.Page != 1 ? [] : [Item(found, channel)];
            return new PagedResult<CampaignVariant>(items, query.Page, query.PageSize, found is null ? 0 : 1);
        }

        var result = await variants.SearchAsync(query, token);
        return new PagedResult<CampaignVariant>(
            result.Items.Select(row => Item(row, channel)).ToArray(), result.Page, result.PageSize, result.TotalCount);
    }

    internal async Task<Dictionary<int, CatalogPrice>> PricesAsync(
        PromotionChannel channel, IEnumerable<int> variantIds, CancellationToken token)
    {
        var ids = variantIds.Distinct().ToArray();
        var rows = await variants.Sellable().Where(variant => ids.Contains(variant.Id))
            .Select(variant => new { variant.Id, variant.SalePrice, variant.WebPrice, variant.MinSalePrice })
            .ToListAsync(token);
        return rows.ToDictionary(row => row.Id, row => new CatalogPrice(
            PromotionCalculator.BaseUnitPrice(channel, row.SalePrice, row.WebPrice), row.MinSalePrice));
    }

    private static CampaignVariant Item(VariantSearchItem row, PromotionChannel channel) =>
        new(row.VariantId, row.ProductId, row.ProductName, row.DisplayName, row.PrimaryCode,
            PromotionCalculator.BaseUnitPrice(channel, row.SalePrice, row.WebPrice), row.MinSalePrice);

    internal sealed record CatalogPrice(decimal Base, decimal Minimum)
    {
        internal decimal Offered(OfferPriceMode mode, decimal value) =>
            mode == OfferPriceMode.Percentage ? Money.ApplyDiscount(Base, value) : value;

        internal bool Accepts(OfferPriceMode mode, decimal value)
        {
            decimal price = Offered(mode, value);
            return price < Base && price >= Minimum;
        }
    }
}
