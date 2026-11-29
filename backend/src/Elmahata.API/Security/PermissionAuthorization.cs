using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace Elmahata.API.Security;

internal sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permissionCode)
    {
        PermissionCode = permissionCode;
    }

    public string PermissionCode { get; }
}

internal sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly PermissionService _permissions;

    public PermissionHandler(PermissionService permissions)
    {
        _permissions = permissions;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.GetUserId() is not int userId)
        {
            return;
        }

        var access = await _permissions.GetAccessAsync(userId);

        if (access is not null && access.Has(requirement.PermissionCode))
        {
            context.Succeed(requirement);
        }
    }
}
