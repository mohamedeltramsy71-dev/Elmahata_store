using System.Text;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Elmahata.Domain.Identity;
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
        options.IncludeErrorDetails = false;
        foreach (var handler in options.TokenHandlers)
        {
            // The issued staff JWT is small; reject oversized inputs before parsing.
            handler.MaximumTokenSizeInBytes = 4096;
        }
        options.TokenValidationParameters = new TokenValidationParameters
        {
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            RequireAudience = true,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            IgnoreTrailingSlashWhenValidatingAudience = false,
            ClockSkew = TimeSpan.Zero,
            ValidTypes = ["JWT"],
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = TokenClaims.UserName,
            LifetimeValidator = IsWithinLifetime,
        };
        options.Events = new JwtBearerEvents { OnTokenValidated = ValidateStaffSessionAsync };
    }

    // A valid signature is not enough: the exact staff session must still be active.
    private async Task ValidateStaffSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal is null ||
            principal.FindAll(TokenClaims.UserId).Count() != 1 ||
            principal.GetUserId() is not int userId || userId <= 0 ||
            principal.FindAll(TokenClaims.SessionId).Count() != 1 ||
            !long.TryParse(principal.FindFirst(TokenClaims.SessionId)?.Value,
                NumberStyles.None, CultureInfo.InvariantCulture, out var sessionId) || sessionId <= 0 ||
            principal.FindAll(TokenClaims.UserName).Count() != 1 ||
            string.IsNullOrWhiteSpace(principal.FindFirst(TokenClaims.UserName)?.Value) ||
            principal.FindAll(TokenClaims.UserType).Count() != 1 ||
            principal.FindFirst(TokenClaims.UserType)?.Value is not
                (nameof(UserType.Owner) or nameof(UserType.DesktopStaff) or nameof(UserType.WebStaff)) ||
            principal.FindAll(TokenClaims.BranchId).Count() > 1 ||
            (principal.HasClaim(claim => claim.Type == TokenClaims.BranchId) &&
                principal.GetNumber(TokenClaims.BranchId) is not > 0))
        {
            context.Fail("Invalid staff identity.");
            return;
        }

        var services = context.HttpContext.RequestServices;
        var cancellationToken = context.HttpContext.RequestAborted;
        var now = _clock.UtcNow;
        var db = services.GetRequiredService<IAppDbContext>();
        // A signed but stale branch claim must not retain access after reassignment.
        // Compare the persisted staff identity in the same session query, before
        // the principal can authorize a request. A valid refresh still issues the
        // current branch; permissions continue to be read separately per request.
        var claimedType = Enum.Parse<UserType>(principal.FindFirst(TokenClaims.UserType)!.Value);
        var claimedBranch = principal.GetNumber(TokenClaims.BranchId);
        var activeSession = await db.RefreshTokens.AsNoTracking().AnyAsync(session =>
            session.Id == sessionId && session.UserId == userId && session.CustomerAccountId == null &&
            session.RevokedAtUtc == null && session.ReplacedByTokenId == null &&
            session.ExpiresAtUtc > now && session.User != null &&
            session.User.UserType == claimedType && session.User.BranchId == claimedBranch, cancellationToken);
        if (!activeSession)
        {
            context.Fail("The staff session is not active.");
            return;
        }

        var permissions = services.GetRequiredService<PermissionService>();
        var access = await permissions.GetAccessAsync(userId, cancellationToken);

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

        return expires is DateTime end && notBefore is DateTime start &&
            start <= now && end > now && end > start &&
            end - start <= JwtTokenService.AccessLifetime;
    }
}
