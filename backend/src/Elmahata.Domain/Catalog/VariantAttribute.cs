using Elmahata.Domain.Common;

namespace Elmahata.Domain.Catalog;

/// <summary>A property variants differ by, such as color or size. Deactivated, never deleted.</summary>
public class VariantAttribute : AuditableEntity
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<VariantAttributeValue> Values { get; } = [];
}
