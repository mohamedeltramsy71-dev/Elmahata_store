using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>Reads the attributes and their values.</summary>
public sealed class VariantAttributeReader
{
    private readonly IAppDbContext _context;

    public VariantAttributeReader(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>One page of the matching attributes, ordered by display order and then by name.</summary>
    public async Task<PagedResult<VariantAttributeDetails>> ListAsync(
        VariantAttributeListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var attributes = _context.VariantAttributes.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            attributes = attributes.Where(attribute => attribute.Name.Contains(search));
        }

        var totalCount = await attributes.CountAsync(cancellationToken);
        var page = await attributes
            .OrderBy(attribute => attribute.DisplayOrder)
            .ThenBy(attribute => attribute.Name)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var values = await ValuesAsync(page.Select(attribute => attribute.Id).ToList(), cancellationToken);
        var items = page
            .Select(attribute => VariantAttributeDetails.Of(attribute, values[attribute.Id].ToList()))
            .ToList();

        return new PagedResult<VariantAttributeDetails>(items, query.Page, query.PageSize, totalCount);
    }

    /// <summary>The values of the given attributes, ordered by display order and then by value.</summary>
    internal async Task<ILookup<int, VariantAttributeValueDetails>> ValuesAsync(
        List<int> attributeIds,
        CancellationToken cancellationToken)
    {
        var values = await _context.VariantAttributeValues
            .AsNoTracking()
            .Where(value => attributeIds.Contains(value.AttributeId))
            .OrderBy(value => value.DisplayOrder)
            .ThenBy(value => value.Value)
            .ToListAsync(cancellationToken);

        return values
            .Select(VariantAttributeValueDetails.Of)
            .ToLookup(value => value.AttributeId);
    }
}
