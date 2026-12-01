using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Roles;
using Elmahata.Domain.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Reusable sets of permissions. The roles of the owner are not reachable here.</summary>
[HasPermission("Users.Manage")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RolesController : ApiControllerBase
{
    private readonly RoleService _roles;
    private readonly RoleReader _reader;

    public RolesController(RoleService roles, RoleReader reader)
    {
        _roles = roles;
        _reader = reader;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RoleListItem>>> List(
        [FromQuery] PermissionScope? scope,
        CancellationToken cancellationToken) =>
        Ok(await _reader.ListAsync(scope, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RoleDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    public async Task<ActionResult<RoleDetails>> Create(
        CreateRoleRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _roles.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        return CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<RoleDetails>> Update(
        int id,
        UpdateRoleRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _roles.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _roles.DeleteAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }
}
