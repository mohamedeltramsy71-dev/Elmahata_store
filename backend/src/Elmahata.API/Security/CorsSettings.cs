namespace Elmahata.API.Security;

public sealed class CorsSettings
{
    public const string SectionName = "Cors";

    /// <summary>The websites whose pages may call the API, such as https://shop.example.</summary>
    public string[] AllowedOrigins { get; set; } = [];

    // Browsers send an origin without a path or a trailing slash, so anything else never matches.
    public bool IsValid() => AllowedOrigins.All(origin =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.IsNullOrEmpty(uri.UserInfo)
        && !origin.Contains('*')
        && string.Equals(origin, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));
}
