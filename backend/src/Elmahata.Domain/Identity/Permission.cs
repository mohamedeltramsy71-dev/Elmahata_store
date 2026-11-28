namespace Elmahata.Domain.Identity;

/// <summary>An entry of the fixed permission catalog.</summary>
public class Permission
{
    public int Id { get; set; }

    /// <summary>Formatted as Module.Action, for example Shifts.Close.</summary>
    public string Code { get; set; } = string.Empty;

    public PermissionScope Scope { get; set; }

    public string Module { get; set; } = string.Empty;

    public string Page { get; set; } = string.Empty;

    public PermissionAction Action { get; set; }

    public string NameAr { get; set; } = string.Empty;

    /// <summary>Owner only permissions are never granted to anyone else.</summary>
    public bool IsOwnerOnly { get; set; }
}
