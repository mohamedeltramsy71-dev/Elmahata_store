using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Users;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[Authorize(Policy = SecurityRegistration.WebStoreOwner)]
[HasPermission("Users.Manage")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebStaffController(WebStaffDirectory staff) : ApiControllerBase
{
    private const string Root = "~/api/v1/web-admin/staff";

    [HttpGet(Root)]
    public async Task<ActionResult<PagedResult<UserListItem>>> List([FromQuery] UserListQuery query, CancellationToken token) =>
        await staff.ListAsync(query, token);

    [HttpGet(Root + "/permissions")]
    public ActionResult<IReadOnlyList<PermissionDefinition>> PermissionCatalog() => Ok(WebStaffDirectory.AvailablePermissions());

    [HttpGet(Root + "/{id:int}")]
    public async Task<ActionResult<UserDetails>> Get(int id, CancellationToken token)
    {
        var result = await staff.GetAsync(id, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost(Root)]
    public async Task<ActionResult<CreatedUser>> Create(CreateUserRequest request, CancellationToken token)
    {
        var result = await staff.CreateAsync(request, token);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.User.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut(Root + "/{id:int}/permissions")]
    public async Task<ActionResult<UserDetails>> SetPermissions(int id, SetUserPermissionsRequest request,
        CancellationToken token)
    {
        var result = await staff.SetPermissionsAsync(id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
