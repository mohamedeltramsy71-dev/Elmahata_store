using Microsoft.AspNetCore.Authorization;

namespace Elmahata.API.Security;

/// <summary>Allows an endpoint only to users who have the permission.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "permission:";

    public HasPermissionAttribute(string permissionCode)
        : base(PolicyPrefix + permissionCode)
    {
    }
}
