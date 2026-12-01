using Elmahata.Domain.Identity;

namespace Elmahata.Application.Roles;

/// <summary>What the activity log keeps about a role.</summary>
internal sealed record RoleSnapshot(
    string Name,
    PermissionScope Scope,
    string? Description,
    IReadOnlyList<string> Permissions)
{
    public static RoleSnapshot Of(Role role, IEnumerable<string> permissionCodes) =>
        new(
            role.Name,
            role.Scope,
            role.Description,
            permissionCodes.Order(StringComparer.Ordinal).ToList());

    // Compared item by item, because the equality of a record only compares the list itself.
    public bool Matches(RoleSnapshot other) =>
        this with { Permissions = other.Permissions } == other
        && Permissions.SequenceEqual(other.Permissions);
}
