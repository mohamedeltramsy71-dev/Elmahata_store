namespace Elmahata.Application.Security;

/// <summary>Claim names of the access token. Permissions are never stored in it.</summary>
public static class TokenClaims
{
    public const string UserId = "sub";
    public const string SessionId = "sid";
    public const string UserName = "name";
    public const string UserType = "user_type";
    public const string BranchId = "branch_id";
}
