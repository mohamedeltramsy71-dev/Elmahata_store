using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>
/// Names the variants of products again after a product or a value is renamed.
/// It changes the tracked variants and leaves saving to the caller.
/// </summary>
public sealed class VariantNamer
{
    private readonly IAppDbContext _context;

    public VariantNamer(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<Result> RefreshAsync(
        IReadOnlyCollection<int> productIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(productIds);

        if (productIds.Count == 0)
        {
            return Result.Success();
        }

        var ids = productIds.ToList();

        // Entities, not projections, so that a name changed but not yet saved is seen.
        var products = await _context.Products
            .Where(product => ids.Contains(product.Id))
            .ToListAsync(cancellationToken);
        var options = await _context.ProductOptions
            .Where(option => ids.Contains(option.ProductId))
            .ToListAsync(cancellationToken);
        var variants = await _context.ProductVariants
            .Where(variant => ids.Contains(variant.ProductId))
            .ToListAsync(cancellationToken);
        var variantIds = variants.Select(variant => variant.Id).ToList();
        var links = await _context.ProductVariantValues
            .Where(link => variantIds.Contains(link.VariantId))
            .ToListAsync(cancellationToken);
        var valueIds = links.Select(link => link.ValueId).Distinct().ToList();
        var values = await _context.VariantAttributeValues
            .Where(value => valueIds.Contains(value.Id))
            .ToDictionaryAsync(value => value.Id, cancellationToken);

        var names = new List<(ProductVariant Variant, string DisplayName)>();

        foreach (var variant in variants)
        {
            var product = products.FirstOrDefault(item => item.Id == variant.ProductId);

            if (product is null)
            {
                continue;
            }

            var order = options
                .Where(option => option.ProductId == product.Id)
                .ToDictionary(option => option.AttributeId, option => option.DisplayOrder);
            var texts = links
                .Where(link => link.VariantId == variant.Id)
                .OrderBy(link => order.GetValueOrDefault(link.AttributeId, int.MaxValue))
                .ThenBy(link => link.AttributeId)
                .Select(link => values[link.ValueId].Value);
            var displayName = ProductNaming.DisplayName(product.Name, texts);

            if (displayName.Length > ProductNaming.MaxDisplayNameLength)
            {
                return Result.Failure(ProductErrors.NameTooLong);
            }

            names.Add((variant, displayName));
        }

        foreach (var (variant, displayName) in names)
        {
            variant.DisplayName = displayName;
            variant.SearchText = ProductNaming.SearchText(displayName);
        }

        return Result.Success();
    }
}
