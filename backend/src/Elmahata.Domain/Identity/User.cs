using Elmahata.Domain.Branches;

namespace Elmahata.Domain.Identity;

/// <summary>
/// A staff account. Users are never deleted: they are deactivated,
/// so their shifts and financial history stay intact.
/// </summary>
public class User : LoginAccount
{
    private string _userName = string.Empty;

    public int Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    /// <summary>Always stored trimmed and in lower case.</summary>
    public string UserName
    {
        get => _userName;
        set => _userName = NormalizeUserName(value);
    }

    public string? Email { get; set; }

    public string? PhoneNumber { get; set; }

    public UserType UserType { get; set; }

    /// <summary>Null means every branch (the owner and website staff).</summary>
    public int? BranchId { get; set; }

    public Branch? Branch { get; set; }

    public bool MustChangePassword { get; set; }

    public ICollection<UserRole> UserRoles { get; } = [];

    public ICollection<UserPermission> UserPermissions { get; } = [];

    /// <summary>The form a user name is stored and searched in.</summary>
    public static string NormalizeUserName(string userName)
    {
        ArgumentNullException.ThrowIfNull(userName);

        return userName.Trim().ToLowerInvariant();
    }
}
