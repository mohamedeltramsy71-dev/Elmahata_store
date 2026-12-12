using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>Finds the variants that can be sold: by a scanned code or by the words of the name.</summary>
public sealed class VariantLookupReader
{
    private readonly IAppDbContext _context;
    private readonly CatalogAccess _access;

    public VariantLookupReader(IAppDbContext context, CatalogAccess access)
    {
        _context = context;
        _access = access;
    }

    /// <summary>The variant of an active code, or null when the code is unknown or off, or the variant is not sold.</summary>
    public async Task<VariantSearchItem?> LookupAsync(string code, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);

        var text = code.Trim();
        var variantId = await _context.ProductCodes
            .AsNoTracking()
            .Where(item => item.Code == text && item.IsActive)
            .Select(item => (int?)item.VariantId)
            .SingleOrDefaultAsync(cancellationToken);

        return variantId is int id ? await FindAsync(id, cancellationToken) : null;
    }

    internal async Task<VariantSearchItem?> FindAsync(int variantId, CancellationToken cancellationToken)
    {
        var found = await Sellable()
            .Where(variant => variant.Id == variantId)
            .Select(variant => variant.Id)
            .ToListAsync(cancellationToken);

        return (await ItemsAsync(found, cancellationToken)).SingleOrDefault();
    }

    public async Task<PagedResult<VariantSearchItem>> SearchAsync(
        VariantSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var variants = Sellable();
        var words = SearchNormalizer.Normalize(query.Q ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (var word in words)
        {
            var part = word;
            variants = variants.Where(variant => variant.SearchText.Contains(part));
        }

        var totalCount = await variants.CountAsync(cancellationToken);
        var ids = await variants
            .OrderBy(variant => variant.DisplayName)
            .ThenBy(variant => variant.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(variant => variant.Id)
            .ToListAsync(cancellationToken);

        return new PagedResult<VariantSearchItem>(
            await ItemsAsync(ids, cancellationToken),
            query.Page,
            query.PageSize,
            totalCount);
    }

    internal IQueryable<ProductVariant> Sellable() =>
        _context.ProductVariants
            .AsNoTracking()
            .Where(variant => variant.IsActive
                && _context.Products.Any(product => product.Id == variant.ProductId && product.IsActive));

    // Keeps the order of the ids.
    private async Task<List<VariantSearchItem>> ItemsAsync(
        IReadOnlyList<int> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.ToList();
        var variants = await _context.ProductVariants
            .AsNoTracking()
            .Where(variant => wanted.Contains(variant.Id))
            .ToDictionaryAsync(variant => variant.Id, cancellationToken);
        var productIds = variants.Values.Select(variant => variant.ProductId).Distinct().ToList();
        var products = await _context.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var primaries = await _context.ProductCodes
            .AsNoTracking()
            .Where(code => wanted.Contains(code.VariantId) && code.IsPrimary && code.IsActive)
            .ToDictionaryAsync(code => code.VariantId, code => code.Code, cancellationToken);
        var withCost = await _access.HasAsync(ProductReader.ViewCostPermission, cancellationToken);

        return ids
            .Where(id => variants.ContainsKey(id) && products.ContainsKey(variants[id].ProductId))
            .Select(id =>
            {
                var variant = variants[id];
                var product = products[variant.ProductId];

                return new VariantSearchItem(
                    variant.Id,
                    product.Id,
                    product.Name,
                    variant.DisplayName,
                    product.IsSerialTracked,
                    variant.SalePrice,
                    variant.MinSalePrice,
                    variant.WebPrice,
                    withCost ? variant.LastPurchaseCost : null,
                    primaries.GetValueOrDefault(id));
            })
            .ToList();
    }
}
