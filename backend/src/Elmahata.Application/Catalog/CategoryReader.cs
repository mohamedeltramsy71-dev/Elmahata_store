using Elmahata.Application.Abstractions;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>Reads the categories.</summary>
public sealed class CategoryReader
{
    private readonly IAppDbContext _context;

    public CategoryReader(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>The whole tree, active or not, ordered by display order and then by name.</summary>
    public async Task<IReadOnlyList<CategoryNode>> TreeAsync(
        CancellationToken cancellationToken = default)
    {
        var categories = await _context.Categories
            .AsNoTracking()
            .OrderBy(category => category.DisplayOrder)
            .ThenBy(category => category.Name)
            .ToListAsync(cancellationToken);

        // The lookup keeps the order, and gives the main categories under the null key.
        var children = categories.ToLookup(category => category.ParentId);

        return Nodes(children, parentId: null);
    }

    private static List<CategoryNode> Nodes(ILookup<int?, Category> children, int? parentId) =>
        children[parentId]
            .Select(category => new CategoryNode(
                category.Id,
                category.ParentId,
                category.Name,
                category.DisplayOrder,
                category.IsActive,
                Nodes(children, category.Id)))
            .ToList();
}
