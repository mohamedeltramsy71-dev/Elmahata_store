using System.Text;

namespace Elmahata.Domain.Catalog;

/// <summary>
/// Prepares text for searching. Stored text and what the user types both go through it,
/// so different spellings of the same word match.
/// </summary>
public static class SearchNormalizer
{
    private const char Alef = 'ا';
    private const char AlefWithMadda = 'آ';
    private const char AlefWithHamzaAbove = 'أ';
    private const char AlefWithHamzaBelow = 'إ';
    private const char TehMarbuta = 'ة';
    private const char Heh = 'ه';
    private const char AlefMaksura = 'ى';
    private const char Yeh = 'ي';
    private const char Tatweel = 'ـ';
    private const char FirstDiacritic = 'ً';
    private const char LastDiacritic = 'ٟ';
    private const char SuperscriptAlef = 'ٰ';
    private const char ArabicZero = '٠';
    private const char ArabicNine = '٩';

    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var result = new StringBuilder(text.Length);
        var pendingSpace = false;

        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = result.Length > 0;
                continue;
            }

            if (IsIgnored(character))
            {
                continue;
            }

            if (pendingSpace)
            {
                result.Append(' ');
                pendingSpace = false;
            }

            result.Append(Map(character));
        }

        return result.ToString();
    }

    private static bool IsIgnored(char character) =>
        character is Tatweel or SuperscriptAlef or (>= FirstDiacritic and <= LastDiacritic);

    private static char Map(char character) => character switch
    {
        AlefWithMadda or AlefWithHamzaAbove or AlefWithHamzaBelow => Alef,
        TehMarbuta => Heh,
        AlefMaksura => Yeh,
        >= ArabicZero and <= ArabicNine => (char)('0' + (character - ArabicZero)),
        _ => char.ToLowerInvariant(character),
    };
}
