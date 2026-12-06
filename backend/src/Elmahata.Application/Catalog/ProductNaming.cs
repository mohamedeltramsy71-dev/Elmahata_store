using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>How a variant is named: the product name and then its values, such as "Cover - iPhone 15 - Black".</summary>
internal static class ProductNaming
{
    public const int MaxDisplayNameLength = 300;

    public static string DisplayName(string productName, IEnumerable<string> values) =>
        string.Join(" - ", values.Prepend(productName));

    public static string SearchText(string displayName) => SearchNormalizer.Normalize(displayName);
}
