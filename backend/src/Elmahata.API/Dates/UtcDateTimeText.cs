using System.Globalization;

namespace Elmahata.API.Dates;

/// <summary>The one way a time is read from a request.</summary>
internal static class UtcDateTimeText
{
    // Every format names its zone. A time without one could mean any zone, so it is refused
    // instead of being guessed.
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mm'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mmzzz",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
    ];

    public static bool TryParse(string? text, out DateTime utc)
    {
        var parsed = DateTimeOffset.TryParseExact(
            text,
            Formats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out var moment);

        utc = parsed ? moment.UtcDateTime : default;

        return parsed;
    }
}
