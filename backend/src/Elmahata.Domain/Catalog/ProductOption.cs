namespace Elmahata.Domain.Catalog;

/// <summary>An attribute that the variants of a product differ by.</summary>
public class ProductOption
{
    public int ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public int AttributeId { get; set; }

    public VariantAttribute Attribute { get; set; } = null!;

    public int DisplayOrder { get; set; }
}
