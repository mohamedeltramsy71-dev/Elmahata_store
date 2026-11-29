namespace Elmahata.API.Security;

/// <summary>The limits an endpoint can ask for, on top of the general one.</summary>
internal static class RateLimitPolicies
{
    public const string Login = "login";
    public const string Refresh = "refresh";
}
