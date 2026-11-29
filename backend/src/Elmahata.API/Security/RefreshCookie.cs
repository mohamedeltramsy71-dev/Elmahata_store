namespace Elmahata.API.Security;

/// <summary>
/// The website keeps its refresh token in a cookie that scripts cannot read. The cookie only
/// counts together with the client type header, which another website cannot add to a request.
/// </summary>
internal static class RefreshCookie
{
    public const string Name = "elmahata_refresh";
    public const string ClientTypeHeader = "X-Client-Type";
    public const string WebClientType = "web";
    private const string Path = "/api/v1/auth";

    public static bool IsWebClient(HttpRequest request) =>
        string.Equals(request.Headers[ClientTypeHeader], WebClientType, StringComparison.OrdinalIgnoreCase);

    public static void Write(HttpResponse response, string refreshToken, DateTime expiresAtUtc)
    {
        var options = CreateOptions();
        options.Expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc));
        response.Cookies.Append(Name, refreshToken, options);
    }

    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, CreateOptions());

    private static CookieOptions CreateOptions() => new()
    {
        HttpOnly = true,
        Secure = true,

        // The website and the API must be served from the same site.
        SameSite = SameSiteMode.Strict,
        Path = Path,
        IsEssential = true,
    };
}
