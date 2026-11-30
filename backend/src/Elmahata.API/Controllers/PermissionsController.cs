using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>The permission catalog is fixed by the system and only read here.</summary>
[HasPermission("Users.Manage")]
public sealed class PermissionsController : ApiControllerBase
{
    private readonly PermissionListService _permissions;

    public PermissionsController(PermissionListService permissions)
    {
        _permissions = permissions;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PermissionListItem>>> List(
        CancellationToken cancellationToken) =>
        Ok(await _permissions.ListAsync(cancellationToken));
}
