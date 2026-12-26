using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Security;

/// <summary>Builds the policy of a permission when an endpoint asks for it.</summary>
internal sealed class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    private static readonly HashSet<string> KnownCodes =
        PermissionCatalog.All.Select(permission => permission.Code).ToHashSet(StringComparer.Ordinal);

    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
        : base(options)
    {
    }

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
        {
            return base.GetPolicyAsync(policyName);
        }

        var code = policyName[HasPermissionAttribute.PolicyPrefix.Length..];

        // A typing mistake must be loud, not a permission that nobody can ever have.
        if (!KnownCodes.Contains(code))
        {
            throw new InvalidOperationException($"The permission '{code}' is not in the catalog.");
        }

        var policy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new PasswordChangedRequirement(), new PermissionRequirement(code))
            .Build();

        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}
