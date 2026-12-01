using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Users;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Staff accounts. They are never deleted, only deactivated.</summary>
[HasPermission("Users.Manage")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsersController : ApiControllerBase
{
    private readonly UserService _users;
    private readonly UserReader _reader;

    public UsersController(UserService users, UserReader reader)
    {
        _users = users;
        _reader = reader;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<UserListItem>>> List(
        [FromQuery] UserListQuery query,
        CancellationToken cancellationToken) =>
        await _reader.ListAsync(query, cancellationToken);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UserDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    public async Task<ActionResult<CreatedUser>> Create(
        CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _users.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        return CreatedAtAction(nameof(Get), new { id = result.Value.User.Id }, result.Value);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<UserDetails>> Update(
        int id,
        UpdateUserRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _users.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, CancellationToken cancellationToken)
    {
        var result = await _users.ActivateAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken cancellationToken)
    {
        var result = await _users.DeactivateAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/reset-password")]
    public async Task<ActionResult<PasswordResetResult>> ResetPassword(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _users.ResetPasswordAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPut("{id:int}/permissions")]
    public async Task<ActionResult<UserDetails>> SetPermissions(
        int id,
        SetUserPermissionsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _users.SetPermissionsAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
