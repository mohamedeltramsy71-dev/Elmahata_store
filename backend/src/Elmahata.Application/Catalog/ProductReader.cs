using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>Reads products and their variants.</summary>
public sealed class ProductReader
{
    internal const string ViewCostPermission = "Products.ViewCost";

    private readonly IAppDbContext _context;
    private readonly CatalogAccess _access;

    public ProductReader(IAppDbContext context, CatalogAccess access)
    {
        _context = context;
        _access = access;
    }

    /// <summary>One page of the matching products, ordered by name.</summary>
    public async Task<PagedResult<ProductListItem>> ListAsync(
        ProductListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var products = _context.Products.AsNoTracking();

        // Every word must be found in the name or in a variant, so "iphone black" finds both.
        var words = SearchNormalizer.Normalize(query.Search ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (var word in words)
        {
            var part = word;
            products = products.Where(product =>
                product.SearchText.Contains(part)
                || _context.ProductVariants.Any(variant =>
                    variant.ProductId == product.Id && variant.SearchText.Contains(part)));
        }

        if (query.CategoryId is { } categoryId)
        {
            var path = await _context.Categories
                .Where(category => category.Id == categoryId)
                .Select(category => category.Path)
                .SingleOrDefaultAsync(cancellationToken);

            if (path is null)
            {
                return new PagedResult<ProductListItem>([], query.Page, query.PageSize, 0);
            }

            products = products.Where(product => _context.Categories.Any(category =>
                category.Id == product.CategoryId && category.Path.StartsWith(path)));
        }

        if (query.BrandId is { } brandId)
        {
            products = products.Where(product => product.BrandId == brandId);
        }

        if (query.IsActive is { } isActive)
        {
            products = products.Where(product => product.IsActive == isActive);
        }

        // A product matches when one of its variants is in the range.
        if (query.MinPrice is not null || query.MaxPrice is not null)
        {
            var lowest = query.MinPrice ?? 0m;
            var highest = query.MaxPrice ?? 1_000_000_000m;
            products = products.Where(product => _context.ProductVariants.Any(variant =>
                variant.ProductId == product.Id
                && variant.SalePrice >= lowest
                && variant.SalePrice <= highest));
        }

        var totalCount = await products.CountAsync(cancellationToken);
        var page = await products
            .OrderBy(product => product.Name)
            .ThenBy(product => product.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(product => new
            {
                product.Id,
                product.Name,
                product.CategoryId,
                product.BrandId,
                product.IsActive,
                product.IsSerialTracked,
            })
            .ToListAsync(cancellationToken);

        var ids = page.Select(product => product.Id).ToList();
        var totals = await _context.ProductVariants
            .AsNoTracking()
            .Where(variant => ids.Contains(variant.ProductId))
            .GroupBy(variant => variant.ProductId)
            .Select(group => new
            {
                ProductId = group.Key,
                Count = group.Count(),
                Lowest = group.Min(variant => variant.SalePrice),
                Highest = group.Max(variant => variant.SalePrice),
            })
            .ToDictionaryAsync(group => group.ProductId, cancellationToken);
        var categories = await CategoryNamesAsync(page.Select(product => product.CategoryId), cancellationToken);
        var brands = await BrandNamesAsync(page.Select(product => product.BrandId), cancellationToken);

        var items = page
            .Select(product =>
            {
                var total = totals.GetValueOrDefault(product.Id);

                return new ProductListItem(
                    product.Id,
                    product.Name,
                    product.CategoryId,
                    product.CategoryId is { } category ? categories.GetValueOrDefault(category) : null,
                    product.BrandId,
                    product.BrandId is { } brand ? brands.GetValueOrDefault(brand) : null,
                    product.IsActive,
                    product.IsSerialTracked,
                    total?.Count ?? 0,
                    total?.Lowest,
                    total?.Highest);
            })
            .ToList();

        return new PagedResult<ProductListItem>(items, query.Page, query.PageSize, totalCount);
    }

    /// <summary>The product with all of its variants, or null when there is none.</summary>
    public async Task<ProductDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var product = await _context.Products
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (product is null)
        {
            return null;
        }

        var options = await _context.ProductOptions
            .AsNoTracking()
            .Where(option => option.ProductId == id)
            .Join(
                _context.VariantAttributes,
                option => option.AttributeId,
                attribute => attribute.Id,
                (option, attribute) => new { attribute.Id, attribute.Name, option.DisplayOrder })
            .OrderBy(option => option.DisplayOrder)
            .ThenBy(option => option.Id)
            .Select(option => new ProductOptionDetails(option.Id, option.Name, option.DisplayOrder))
            .ToListAsync(cancellationToken);
        var variants = await VariantsAsync(id, variantId: null, options, cancellationToken);
        var categories = await CategoryNamesAsync([product.CategoryId], cancellationToken);
        var brands = await BrandNamesAsync([product.BrandId], cancellationToken);

        return new ProductDetails(
            product.Id,
            product.Name,
            product.CategoryId,
            product.CategoryId is { } category ? categories.GetValueOrDefault(category) : null,
            product.BrandId,
            product.BrandId is { } brand ? brands.GetValueOrDefault(brand) : null,
            product.Description,
            product.IsSerialTracked,
            product.ReturnAllowed,
            product.ReturnDays,
            product.ExchangeDays,
            product.WarrantyDays,
            product.PolicyNotes,
            product.IsActive,
            options,
            variants);
    }

    /// <summary>One variant, or null when there is none.</summary>
    public async Task<VariantDetails?> GetVariantAsync(int id, CancellationToken cancellationToken = default)
    {
        var productId = await _context.ProductVariants
            .AsNoTracking()
            .Where(variant => variant.Id == id)
            .Select(variant => (int?)variant.ProductId)
            .SingleOrDefaultAsync(cancellationToken);

        if (productId is null)
        {
            return null;
        }

        var options = await _context.ProductOptions
            .AsNoTracking()
            .Where(option => option.ProductId == productId)
            .Select(option => new ProductOptionDetails(option.AttributeId, string.Empty, option.DisplayOrder))
            .ToListAsync(cancellationToken);
        var variants = await VariantsAsync(productId.Value, id, options, cancellationToken);

        return variants.SingleOrDefault();
    }

    private async Task<List<VariantDetails>> VariantsAsync(
        int productId,
        int? variantId,
        IReadOnlyList<ProductOptionDetails> options,
        CancellationToken cancellationToken)
    {
        var withCost = await _access.HasAsync(ViewCostPermission, cancellationToken);
        var variants = await _context.ProductVariants
            .AsNoTracking()
            .Where(variant => variant.ProductId == productId && (variantId == null || variant.Id == variantId))
            .OrderByDescending(variant => variant.IsDefault)
            .ThenBy(variant => variant.Id)
            .ToListAsync(cancellationToken);
        var ids = variants.Select(variant => variant.Id).ToList();
        var links = await _context.ProductVariantValues
            .AsNoTracking()
            .Where(link => ids.Contains(link.VariantId))
            .Join(
                _context.VariantAttributes,
                link => link.AttributeId,
                attribute => attribute.Id,
                (link, attribute) => new { link.VariantId, link.AttributeId, AttributeName = attribute.Name, link.ValueId })
            .Join(
                _context.VariantAttributeValues,
                link => link.ValueId,
                value => value.Id,
                (link, value) => new
                {
                    link.VariantId,
                    link.AttributeId,
                    link.AttributeName,
                    link.ValueId,
                    value.Value,
                })
            .ToListAsync(cancellationToken);
        var order = options.ToDictionary(option => option.AttributeId, option => option.DisplayOrder);

        return variants
            .Select(variant => VariantDetails.Of(
                variant,
                links
                    .Where(link => link.VariantId == variant.Id)
                    .OrderBy(link => order.GetValueOrDefault(link.AttributeId, int.MaxValue))
                    .ThenBy(link => link.AttributeId)
                    .Select(link => new VariantValueDetails(
                        link.AttributeId,
                        link.AttributeName,
                        link.ValueId,
                        link.Value))
                    .ToList(),
                withCost))
            .ToList();
    }

    private async Task<Dictionary<int, string>> CategoryNamesAsync(
        IEnumerable<int?> ids,
        CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();

        return await _context.Categories
            .AsNoTracking()
            .Where(category => wanted.Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
    }

    private async Task<Dictionary<int, string>> BrandNamesAsync(
        IEnumerable<int?> ids,
        CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();

        return await _context.Brands
            .AsNoTracking()
            .Where(brand => wanted.Contains(brand.Id))
            .ToDictionaryAsync(brand => brand.Id, brand => brand.Name, cancellationToken);
    }
}
