using System.Text;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Security;
using Elmahata.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Elmahata.API.Security;

/// <summary>How an access token is checked.</summary>
internal sealed class JwtBearerOptionsSetup : IConfigureNamedOptions<JwtBearerOptions>
{
    private readonly IOptions<JwtSettings> _settings;
    private readonly IClock _clock;

    public JwtBearerOptionsSetup(IOptions<JwtSettings> settings, IClock clock)
    {
        _settings = settings;
        _clock = clock;
    }

    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name == JwtBearerDefaults.AuthenticationScheme)
        {
            Configure(options);
        }
    }

    public void Configure(JwtBearerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var settings = _settings.Value;

        // Claims keep the names they have in the token.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = TokenClaims.UserName,
            LifetimeValidator = IsWithinLifetime,
        };
        options.Events = new JwtBearerEvents { OnTokenValidated = RejectInactiveUserAsync };
    }

    // A valid token is not enough: a disabled user is refused immediately.
    private static async Task RejectInactiveUserAsync(TokenValidatedContext context)
    {
        var permissions = context.HttpContext.RequestServices.GetRequiredService<PermissionService>();
        var access = context.Principal?.GetUserId() is int userId
            ? await permissions.GetAccessAsync(userId, context.HttpContext.RequestAborted)
            : null;

        if (access is not { IsActive: true })
        {
            context.Fail("The user is not active.");
        }
    }

    private bool IsWithinLifetime(
        DateTime? notBefore,
        DateTime? expires,
        SecurityToken securityToken,
        TokenValidationParameters validationParameters)
    {
        var now = _clock.UtcNow;

        return expires > now && (notBefore is null || notBefore <= now);
    }
}
