using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>An attribute with all of its values, active or not.</summary>
public sealed record VariantAttributeDetails(
    int Id,
    string Name,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<VariantAttributeValueDetails> Values)
{
    internal static VariantAttributeDetails Of(
        VariantAttribute attribute,
        IReadOnlyList<VariantAttributeValueDetails> values) =>
        new(attribute.Id, attribute.Name, attribute.DisplayOrder, attribute.IsActive, values);
}

public sealed record VariantAttributeValueDetails(
    int Id,
    int AttributeId,
    string Value,
    int DisplayOrder,
    bool IsActive)
{
    internal static VariantAttributeValueDetails Of(VariantAttributeValue value) =>
        new(value.Id, value.AttributeId, value.Value, value.DisplayOrder, value.IsActive);
}
