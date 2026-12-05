using Elmahata.Domain.Common;

namespace Elmahata.Domain.Catalog;

/// <summary>One value of an attribute. Deactivated, never deleted.</summary>
public class VariantAttributeValue : AuditableEntity
{
    public int Id { get; set; }

    public int AttributeId { get; set; }

    public VariantAttribute Attribute { get; set; } = null!;

    public string Value { get; set; } = string.Empty;

    public string SearchText { get; set; } = string.Empty;

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
