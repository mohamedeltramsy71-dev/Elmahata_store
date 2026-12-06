using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

public sealed record BrandDetails(int Id, string Name, bool IsActive)
{
    internal static BrandDetails Of(Brand brand) => new(brand.Id, brand.Name, brand.IsActive);
}
