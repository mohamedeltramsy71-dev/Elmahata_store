namespace Elmahata.Domain.Catalog;

/// <summary>The value a variant has for one attribute.</summary>
public class ProductVariantValue
{
    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public int AttributeId { get; set; }

    public VariantAttribute Attribute { get; set; } = null!;

    public int ValueId { get; set; }

    public VariantAttributeValue Value { get; set; } = null!;
}
