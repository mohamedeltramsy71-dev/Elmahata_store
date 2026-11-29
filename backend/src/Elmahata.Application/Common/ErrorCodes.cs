namespace Elmahata.Application.Common;

/// <summary>
/// Stable codes returned to clients. Clients depend on them, so existing values never change.
/// Feature specific codes are added together with their feature.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";

    // Authentication
    public const string InvalidCredentials = "invalid_credentials";
    public const string AccountLocked = "account_locked";
    public const string AccountDisabled = "account_disabled";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string WrongCurrentPassword = "wrong_current_password";
    public const string PasswordUnchanged = "password_unchanged";

    // Client version
    public const string ClientVersionRequired = "client_version_required";
    public const string InvalidClientVersion = "invalid_client_version";
    public const string ClientUpgradeRequired = "client_upgrade_required";
}
