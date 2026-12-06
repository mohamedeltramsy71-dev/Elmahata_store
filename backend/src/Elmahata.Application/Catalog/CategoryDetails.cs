using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>One category, as returned after it is added or changed.</summary>
public sealed record CategoryDetails(
    int Id,
    int? ParentId,
    string Name,
    int DisplayOrder,
    string Path,
    bool IsActive)
{
    internal static CategoryDetails Of(Category category) =>
        new(
            category.Id,
            category.ParentId,
            category.Name,
            category.DisplayOrder,
            category.Path,
            category.IsActive);
}

/// <summary>A category in the tree, with the categories under it.</summary>
public sealed record CategoryNode(
    int Id,
    int? ParentId,
    string Name,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<CategoryNode> Children);
