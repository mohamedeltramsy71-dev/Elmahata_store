using System.Security.Claims;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Security;
using Elmahata.Domain.Identity;

namespace Elmahata.API.Security;

/// <summary>The current user as described by the access token of the request.</summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public bool IsAuthenticated => Principal is not null;

    public int? UserId => Principal?.GetUserId();

    public int? BranchId => Principal?.GetNumber(TokenClaims.BranchId);

    // The owner works in every branch, and so does website staff without a branch.
    public bool HasAllBranchAccess => Principal?.FindFirst(TokenClaims.UserType)?.Value switch
    {
        nameof(UserType.Owner) => true,
        nameof(UserType.WebStaff) => BranchId is null,
        _ => false,
    };

    // Read on every use, because the user is only known after authentication.
    private ClaimsPrincipal? Principal =>
        _accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user &&
        user.Identities.All(identity => identity.AuthenticationType != CustomerSessionAuthentication.SchemeName) ? user : null;
}
