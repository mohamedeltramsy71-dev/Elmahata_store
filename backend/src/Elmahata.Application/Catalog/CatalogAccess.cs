using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;

namespace Elmahata.Application.Catalog;

/// <summary>Asks whether the current user holds a permission, for rules inside the services.</summary>
public sealed class CatalogAccess
{
    private readonly PermissionService _permissions;
    private readonly ICurrentUser _currentUser;

    public CatalogAccess(PermissionService permissions, ICurrentUser currentUser)
    {
        _permissions = permissions;
        _currentUser = currentUser;
    }

    public async Task<bool> HasAsync(string permissionCode, CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId is not { } userId)
        {
            return false;
        }

        var access = await _permissions.GetAccessAsync(userId, cancellationToken);

        return access is not null && access.Has(permissionCode);
    }
}
