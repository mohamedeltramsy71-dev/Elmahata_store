namespace Elmahata.Domain.Identity;

/// <summary>A reusable set of permissions.</summary>
public class Role
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public PermissionScope Scope { get; set; }

    /// <summary>System roles cannot be deleted.</summary>
    public bool IsSystem { get; set; }

    public string? Description { get; set; }

    public ICollection<RolePermission> RolePermissions { get; } = [];
}
