using System.Globalization;
using System.Text;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Security;
using Elmahata.Domain.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Elmahata.Infrastructure.Security;

public sealed class JwtTokenService : ITokenService
{
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(30);

    private readonly IOptions<JwtSettings> _options;
    private readonly IClock _clock;

    public JwtTokenService(IOptions<JwtSettings> options, IClock clock)
    {
        _options = options;
        _clock = clock;
    }

    public AccessToken CreateAccessToken(User user, long sessionId)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sessionId);

        var settings = _options.Value;
        var now = _clock.UtcNow;

        // Tokens store whole seconds, so the returned expiry matches the token exactly.
        var issuedAt = new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);
        var expiresAt = issuedAt + AccessLifetime;

        var claims = new Dictionary<string, object>
        {
            [TokenClaims.UserId] = user.Id.ToString(CultureInfo.InvariantCulture),
            [TokenClaims.SessionId] = sessionId.ToString(CultureInfo.InvariantCulture),
            [TokenClaims.UserName] = user.UserName,
            [TokenClaims.UserType] = user.UserType.ToString(),
        };

        if (user.BranchId is int branchId)
        {
            claims[TokenClaims.BranchId] = branchId;
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));

        var descriptor = new SecurityTokenDescriptor
        {
            TokenType = "JWT",
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = expiresAt,
            Claims = claims,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(new JsonWebTokenHandler().CreateToken(descriptor), expiresAt);
    }
}
