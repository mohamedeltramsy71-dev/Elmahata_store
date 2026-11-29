namespace Elmahata.Domain.Identity;

public enum UserType : byte
{
    Owner = 1,
    DesktopStaff = 2,
    WebStaff = 3,
}

public enum PermissionScope : byte
{
    Desktop = 1,
    Web = 2,
}

public enum PermissionAction : byte
{
    View = 1,
    Create = 2,
    Update = 3,
    Delete = 4,
    Print = 5,
    Export = 6,
    Approve = 7,
    Special = 8,
}

public enum PermissionEffect : byte
{
    Allow = 1,
    Deny = 2,
}
