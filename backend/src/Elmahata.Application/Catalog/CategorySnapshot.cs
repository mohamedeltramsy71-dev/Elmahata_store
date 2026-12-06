using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>What the activity log keeps about a category.</summary>
internal sealed record CategorySnapshot(string Name, int? ParentId, int DisplayOrder, bool IsActive)
{
    public static CategorySnapshot Of(Category category) =>
        new(category.Name, category.ParentId, category.DisplayOrder, category.IsActive);
}
