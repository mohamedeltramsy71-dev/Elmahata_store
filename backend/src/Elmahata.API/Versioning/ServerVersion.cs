namespace Elmahata.API.Versioning;

/// <summary>The version set in Directory.Build.props.</summary>
internal static class ServerVersion
{
    public static string Current { get; } =
        typeof(ServerVersion).Assembly.GetName().Version?.ToString(3)
        ?? throw new InvalidOperationException("The server has no version.");
}
