namespace Elmahata.Application.Authorization;

/// <summary>What a user may do right now.</summary>
public sealed record UserAccess(bool IsActive, bool MustChangePassword, IReadOnlySet<string> Permissions)
{
    public bool Has(string permissionCode) => Permissions.Contains(permissionCode);
}
