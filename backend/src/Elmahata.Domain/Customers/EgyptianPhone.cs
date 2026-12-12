using System.Text;

namespace Elmahata.Domain.Customers;

/// <summary>Canonical Egyptian phone numbers for the customer directory.</summary>
public static class EgyptianPhone
{
    public const int MaxInputLength = 30;

    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input) || input.Length > MaxInputLength)
        {
            return false;
        }

        var compact = new StringBuilder(input.Length);
        foreach (char character in input)
        {
            if (char.IsWhiteSpace(character) || character is '-' or '(' or ')' or '.')
            {
                continue;
            }

            if (character == '+' && compact.Length == 0)
            {
                compact.Append(character);
                continue;
            }

            char digit = character switch
            {
                >= '٠' and <= '٩' => (char)('0' + character - '٠'),
                >= '۰' and <= '۹' => (char)('0' + character - '۰'),
                _ => character,
            };

            if (!char.IsAsciiDigit(digit))
            {
                return false;
            }

            compact.Append(digit);
        }

        string number = compact.ToString();
        string national = number switch
        {
            _ when number.StartsWith("+20", StringComparison.Ordinal) => number[3..],
            _ when number.StartsWith("0020", StringComparison.Ordinal) => number[4..],
            _ when number.StartsWith("20", StringComparison.Ordinal) => number[2..],
            _ when number.StartsWith('0') => number[1..],
            _ => string.Empty,
        };

        bool isValid = national.Length switch
        {
            8 or 9 => national[0] is >= '1' and <= '9',
            10 => national[..2] is "10" or "11" or "12" or "15",
            _ => false,
        };

        if (isValid)
        {
            normalized = "+20" + national;
        }

        return isValid;
    }
}
