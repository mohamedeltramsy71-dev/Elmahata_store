using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>What the activity log keeps about a brand.</summary>
internal sealed record BrandSnapshot(string Name, bool IsActive)
{
    public static BrandSnapshot Of(Brand brand) => new(brand.Name, brand.IsActive);
}
