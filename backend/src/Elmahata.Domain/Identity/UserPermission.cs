namespace Elmahata.Domain.Identity;

/// <summary>A permission allowed or denied for one user, on top of the user's roles.</summary>
public class UserPermission
{
    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public int PermissionId { get; set; }

    public Permission Permission { get; set; } = null!;

    public PermissionEffect Effect { get; set; }
}
