using Elmahata.Domain.Identity;

namespace Elmahata.Application.Users;

/// <summary>What the activity log keeps about a user. It holds no password data.</summary>
internal sealed record UserSnapshot(
    string FullName,
    string UserName,
    string? Email,
    string? PhoneNumber,
    UserType UserType,
    int? BranchId,
    IReadOnlyList<string> Roles)
{
    public static UserSnapshot Of(User user, IEnumerable<string> roleNames) =>
        new(
            user.FullName,
            user.UserName,
            user.Email,
            user.PhoneNumber,
            user.UserType,
            user.BranchId,
            roleNames.Order(StringComparer.Ordinal).ToList());

    // Compared item by item, because the equality of a record only compares the list itself.
    public bool Matches(UserSnapshot other) =>
        this with { Roles = other.Roles } == other && Roles.SequenceEqual(other.Roles);
}
