using Elmahata.Domain.Identity;

namespace Elmahata.Application.Activity;

/// <summary>Who did a recorded operation, and in which branch.</summary>
public sealed record ActivityActor(int? UserId, int? BranchId)
{
    /// <summary>For a user who is known before the request has a current user.</summary>
    public static ActivityActor Of(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new ActivityActor(user.Id, user.BranchId);
    }

    /// <summary>For something the system did by itself.</summary>
    public static ActivityActor Automatic(int? branchId) => new(UserId: null, branchId);
}
