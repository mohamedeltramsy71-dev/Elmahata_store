using System.Text.RegularExpressions;
using Elmahata.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Elmahata.Infrastructure.Security;

/// <summary>Validate effective configuration without connecting or exposing its values.</summary>
public static class StartupConfigurationPolicy
{
    private static readonly string[] DeliverySections =
        ["WebCustomerProof:Email", "WebCustomerProof:Phone", "WebContactDelivery"];

    public static IReadOnlyList<string> GetErrors(IConfiguration configuration, bool requireVerifiedSqlTransport = false)
    {
        var errors = new List<string>();
        var connection = configuration.GetConnectionString("Default");
        try
        {
            if (string.IsNullOrWhiteSpace(connection))
                errors.Add("ConnectionStrings:Default is required.");
            else
            {
                var sql = new SqlConnectionStringBuilder(connection);
                if (string.IsNullOrWhiteSpace(sql.DataSource) || string.IsNullOrWhiteSpace(sql.InitialCatalog))
                    errors.Add("ConnectionStrings:Default must specify a server and database.");
                if (sql.MultipleActiveResultSets)
                    errors.Add("ConnectionStrings:Default must disable MultipleActiveResultSets.");
                if (requireVerifiedSqlTransport)
                    errors.AddRange(ConnectionStringPolicy.GetTransportErrors(sql));
            }
        }
        catch (ArgumentException)
        {
            // SqlClient parse errors can include fragments of the supplied configuration.
            errors.Add("ConnectionStrings:Default has invalid syntax.");
        }
        catch (FormatException)
        {
            errors.Add("ConnectionStrings:Default has invalid syntax.");
        }

        foreach (var name in DeliverySections)
        {
            var section = configuration.GetSection(name);
            // No endpoint and no token deliberately disables an optional integration.
            if (string.IsNullOrEmpty(section["Endpoint"]) && string.IsNullOrEmpty(section["BearerToken"]) &&
                string.IsNullOrEmpty(section["AllowedHost"]))
                continue;
            if (!IsSafeEndpoint(section["Endpoint"], out var endpoint) ||
                !OutboundNetworkPolicy.IsAllowedHost(endpoint!, section["AllowedHost"]))
                errors.Add($"{name}:Endpoint must be an absolute HTTPS URL on port 443 matching AllowedHost, without user info, query or fragment.");
            if (!IsSafeBearer(section["BearerToken"]))
                errors.Add($"{name}:BearerToken must be a valid bearer credential.");
        }

        var clientId = configuration["WebGoogle:ClientId"];
        if (!string.IsNullOrEmpty(clientId) && !IsValidGoogleClientId(clientId))
            errors.Add("WebGoogle:ClientId must be a Google OAuth client identifier.");
        return errors;
    }

    // Revalidate at use time as configuration may reload after startup.
    public static bool TryGetDeliveryConfiguration(IConfigurationSection section, out Uri endpoint, out string? credential)
    {
        credential = section["BearerToken"];
        if (IsSafeEndpoint(section["Endpoint"], out var parsed) &&
            OutboundNetworkPolicy.IsAllowedHost(parsed!, section["AllowedHost"]) && IsSafeBearer(credential))
        {
            endpoint = parsed!;
            return true;
        }
        endpoint = null!;
        credential = null;
        return false;
    }

    public static bool IsValidGoogleClientId(string? clientId) =>
        clientId is { Length: > 0 and <= 256 } &&
        Regex.IsMatch(clientId, @"\A[A-Za-z0-9_-]+\.apps\.googleusercontent\.com\z", RegexOptions.CultureInvariant);

    private static bool IsSafeEndpoint(string? value, out Uri? uri)
    {
        uri = null;
        return !string.IsNullOrEmpty(value) && !value.Any(char.IsWhiteSpace) &&
            !value.Any(char.IsControl) &&
            Uri.TryCreate(value, UriKind.Absolute, out uri) &&
            uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(uri.Host) &&
            string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) &&
            string.IsNullOrEmpty(uri.Fragment) && !value.Contains('\\');
    }

    // Empty is allowed for a gateway whose authentication is provided externally.
    private static bool IsSafeBearer(string? value) =>
        string.IsNullOrEmpty(value) ||
        Regex.IsMatch(value, @"\A[A-Za-z0-9._~+/-]+=*\z", RegexOptions.CultureInvariant);
}
