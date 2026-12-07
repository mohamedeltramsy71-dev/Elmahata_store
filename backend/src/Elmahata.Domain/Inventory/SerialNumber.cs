namespace Elmahata.Domain.Inventory;

/// <summary>
/// The number that identifies one piece. A value of 15 digits is an IMEI and must pass the
/// Luhn check. Anything else is a serial number. Digits written in Arabic are read as the same
/// digits in 0-9.
/// </summary>
public static class SerialNumber
{
    private const int ImeiLength = 15;

    /// <summary>
    /// The value as it is checked and saved. Spaces and dashes are removed from an IMEI,
    /// and a serial number only loses its outer spaces.
    /// </summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var latin = ToLatinDigits(value);
        var compact = string.Concat(latin.Where(character => !char.IsWhiteSpace(character) && character != '-'));

        return IsImei(compact) ? compact : latin.Trim();
    }

    /// <summary>Arabic-Indic and Eastern Arabic digits become 0-9, so one number has one spelling.</summary>
    private static string ToLatinDigits(string value) =>
        string.Create(value.Length, value, static (span, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                var character = source[index];

                span[index] = character switch
                {
                    >= '\u0660' and <= '\u0669' => (char)('0' + (character - '\u0660')),
                    >= '\u06F0' and <= '\u06F9' => (char)('0' + (character - '\u06F0')),
                    _ => character,
                };
            }
        });

    public static bool IsImei(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.Length == ImeiLength && value.All(char.IsAsciiDigit);
    }

    /// <summary>Whether a normalized value can be saved.</summary>
    public static bool IsValid(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return !string.IsNullOrWhiteSpace(value) && (!IsImei(value) || PassesLuhn(value));
    }

    // Every second digit from the right is doubled, and the digit sum must end in zero.
    private static bool PassesLuhn(string digits)
    {
        var sum = 0;

        for (var position = 0; position < digits.Length; position++)
        {
            var digit = digits[digits.Length - 1 - position] - '0';

            if (position % 2 == 1)
            {
                digit *= 2;

                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }
}
