using Elmahata.Domain.Common;

namespace Elmahata.Domain.Branches;

public class Branch : AuditableEntity
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Address { get; set; }

    public string? Phone { get; set; }

    /// <summary>Exactly one branch is the main branch.</summary>
    public bool IsMain { get; set; }

    public bool IsActive { get; set; } = true;
}
