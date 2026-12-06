using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>Reads the brands.</summary>
public sealed class BrandReader
{
    private readonly IAppDbContext _context;

    public BrandReader(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>One page of the matching brands, active or not, ordered by name.</summary>
    public async Task<PagedResult<BrandDetails>> ListAsync(
        BrandListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var brands = _context.Brands.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            brands = brands.Where(brand => brand.Name.Contains(search));
        }

        var totalCount = await brands.CountAsync(cancellationToken);
        var items = await brands
            .OrderBy(brand => brand.Name)
            .ThenBy(brand => brand.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(brand => new BrandDetails(brand.Id, brand.Name, brand.IsActive))
            .ToListAsync(cancellationToken);

        return new PagedResult<BrandDetails>(items, query.Page, query.PageSize, totalCount);
    }
}
