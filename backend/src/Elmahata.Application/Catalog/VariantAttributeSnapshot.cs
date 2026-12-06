using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>What the activity log keeps about an attribute.</summary>
internal sealed record VariantAttributeSnapshot(string Name, int DisplayOrder, bool IsActive)
{
    public static VariantAttributeSnapshot Of(VariantAttribute attribute) =>
        new(attribute.Name, attribute.DisplayOrder, attribute.IsActive);
}

/// <summary>What the activity log keeps about a value of an attribute.</summary>
internal sealed record VariantAttributeValueSnapshot(
    int AttributeId,
    string Value,
    int DisplayOrder,
    bool IsActive)
{
    public static VariantAttributeValueSnapshot Of(VariantAttributeValue value) =>
        new(value.AttributeId, value.Value, value.DisplayOrder, value.IsActive);
}
