using Elmahata.Domain.Identity;

namespace Elmahata.Application.Roles;

/// <summary>A role as shown in the list.</summary>
public sealed record RoleListItem(
    int Id,
    string Name,
    PermissionScope Scope,
    bool IsSystem,
    string? Description);

/// <summary>A role with the codes of the permissions it gives.</summary>
public sealed record RoleDetails(
    int Id,
    string Name,
    PermissionScope Scope,
    bool IsSystem,
    string? Description,
    IReadOnlyList<string> Permissions);
