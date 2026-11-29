using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace Elmahata.API.Security;

internal sealed class PasswordChangedRequirement : IAuthorizationRequirement
{
}

/// <summary>A temporary password only opens the endpoints needed to replace it.</summary>
internal sealed class PasswordChangedHandler : AuthorizationHandler<PasswordChangedRequirement>
{
    private readonly PermissionService _permissions;

    public PasswordChangedHandler(PermissionService permissions)
    {
        _permissions = permissions;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PasswordChangedRequirement requirement)
    {
        if (context.Resource is HttpContext http
            && http.GetEndpoint()?.Metadata.GetMetadata<AllowBeforePasswordChangeAttribute>() is not null)
        {
            context.Succeed(requirement);

            return;
        }

        if (context.User.GetUserId() is not int userId)
        {
            return;
        }

        var access = await _permissions.GetAccessAsync(userId);

        if (access is { IsActive: true, MustChangePassword: false })
        {
            context.Succeed(requirement);
        }
    }
}
