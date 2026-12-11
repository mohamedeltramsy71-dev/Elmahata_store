using System.Globalization;

namespace Elmahata.Domain.Suppliers;

/// <summary>Validation and masking rules for Egyptian 14-digit national IDs.</summary>
public static class EgyptianNationalId
{
    public const int Length = 14;
    private const int Last4Length = 4;

    /// <summary>Trims whitespace and returns null if the input is empty.</summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim();
    }

    /// <summary>Validates that the value is a 14-digit Egyptian national ID with a valid century and birth date.</summary>
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string normalized = value.Trim();
        if (normalized.Length != Length)
        {
            return false;
        }

        foreach (char c in normalized)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        int century = normalized[0] switch
        {
            '2' => 1900,
            '3' => 2000,
            _ => 0,
        };

        if (century == 0)
        {
            return false;
        }

        int year = century + int.Parse(normalized.AsSpan(1, 2), CultureInfo.InvariantCulture);
        int month = int.Parse(normalized.AsSpan(3, 2), CultureInfo.InvariantCulture);
        int day = int.Parse(normalized.AsSpan(5, 2), CultureInfo.InvariantCulture);

        if (month is < 1 or > 12)
        {
            return false;
        }

        return day >= 1 && day <= DateTime.DaysInMonth(year, month);
    }

    /// <summary>Returns the last 4 digits of a valid national ID.</summary>
    public static string GetLast4(string nationalId)
    {
        if (!IsValid(nationalId))
        {
            throw new ArgumentException("Invalid Egyptian national ID.", nameof(nationalId));
        }

        string normalized = nationalId.Trim();
        return normalized[^Last4Length..];
    }

    /// <summary>Formats a masked display string such as **********1234 from the last 4 digits.</summary>
    public static string MaskFromLast4(string last4)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(last4);
        return new string('*', Length - last4.Length) + last4;
    }
}
