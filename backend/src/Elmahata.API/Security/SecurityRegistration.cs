using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Security;
using Elmahata.Domain.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace Elmahata.API.Security;

internal static class SecurityRegistration
{
    internal const string WebStoreOwner = "WebStoreOwner";

    /// <summary>
    /// Every endpoint requires a signed in user unless it is explicitly marked as anonymous.
    /// </summary>
    public static IServiceCollection AddApiSecurity(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<PermissionService>();

        services.ConfigureOptions<JwtBearerOptionsSetup>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer()
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, CustomerSessionAuthentication>(
                CustomerSessionAuthentication.SchemeName, _ => { });

        var signedIn = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new PasswordChangedRequirement())
            .Build();

        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(signedIn)
            .SetFallbackPolicy(signedIn)
            .AddPolicy(CustomerSessionAuthentication.SchemeName, policy => policy
                .AddAuthenticationSchemes(CustomerSessionAuthentication.SchemeName)
                .RequireAuthenticatedUser())
            .AddPolicy(WebStoreOwner, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(TokenClaims.UserType, nameof(UserType.Owner))
                .AddRequirements(new PasswordChangedRequirement()));
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PasswordChangedHandler>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();

        return services;
    }
}
