using System.Globalization;
using System.Security.Claims;
using Elmahata.Application.Security;

namespace Elmahata.API.Security;

internal static class ClaimsPrincipalExtensions
{
    public static int? GetUserId(this ClaimsPrincipal principal) => principal.GetNumber(TokenClaims.UserId);

    public static int? GetNumber(this ClaimsPrincipal principal, string claimType) =>
        int.TryParse(
            principal.FindFirst(claimType)?.Value,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var number)
            ? number
            : null;
}
