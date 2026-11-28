using Elmahata.Application.Abstractions;

namespace Elmahata.API.Security;

/// <summary>
/// Used until authentication is added: every request is anonymous and sees no branch data.
/// </summary>
internal sealed class AnonymousCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => false;

    public int? UserId => null;

    public int? BranchId => null;

    public bool HasAllBranchAccess => false;
}
