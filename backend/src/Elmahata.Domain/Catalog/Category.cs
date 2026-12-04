using Elmahata.Domain.Common;

namespace Elmahata.Domain.Catalog;

/// <summary>A node of the category tree, also used as a website section.</summary>
public class Category : AuditableEntity, ISoftDelete
{
    public int Id { get; set; }

    public int? ParentId { get; set; }

    public Category? Parent { get; set; }

    public string Name { get; set; } = string.Empty;

    public int DisplayOrder { get; set; }

    /// <summary>The ids from the root to this category, such as "/1/5/12/".</summary>
    public string Path { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }
}
