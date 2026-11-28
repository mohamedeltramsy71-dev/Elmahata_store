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
}
