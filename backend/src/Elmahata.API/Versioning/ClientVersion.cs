using System.Diagnostics.CodeAnalysis;

namespace Elmahata.API.Versioning;

/// <summary>A client version is written as three numbers, such as 1.4.0.</summary>
internal static class ClientVersion
{
    public static bool TryParse(string? text, [NotNullWhen(true)] out Version? version)
    {
        if (Version.TryParse(text, out var parsed) && parsed.Build >= 0 && parsed.Revision < 0)
        {
            version = parsed;

            return true;
        }

        version = null;

        return false;
    }
}
