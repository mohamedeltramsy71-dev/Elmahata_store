using Elmahata.Domain.Common;

namespace Elmahata.Domain.Catalog;

/// <summary>A product brand.</summary>
public class Brand : AuditableEntity, ISoftDelete
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }
}
