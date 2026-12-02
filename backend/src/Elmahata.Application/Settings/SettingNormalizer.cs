using System.Globalization;

namespace Elmahata.Application.Settings;

/// <summary>
/// Turns what was written for a setting into the one form that is saved, or says why it
/// cannot be saved. Numbers always use a point, whatever the language of the machine.
/// </summary>
internal static class SettingNormalizer
{
    private const int MaxNameLength = 100;
    private const int MaxPhoneLength = 20;
    private const decimal MaxTaxRate = 100m;
    private const int LastHour = 23;

    /// <summary>The saved value is null for an empty phone number.</summary>
    public static bool TryNormalize(string key, string raw, out string? value, out string error)
    {
        value = null;
        error = string.Empty;
        var text = raw.Trim();

        switch (key)
        {
            case SettingKeys.StoreName:
                if (text.Length is 0 or > MaxNameLength)
                {
                    error = "اسم المحل مطلوب وحده الأقصى 100 حرف.";
                    return false;
                }

                value = text;
                return true;

            case SettingKeys.StorePhone:
                if (text.Length > MaxPhoneLength || !text.All(IsPhoneCharacter))
                {
                    error = "اكتب رقماً من أرقام و+ ومسافات وشرطة، وحده الأقصى 20 حرفاً.";
                    return false;
                }

                value = text.Length == 0 ? null : text;
                return true;

            case SettingKeys.Currency:
                if (text.Length != 3 || !text.All(char.IsAsciiLetter))
                {
                    error = "اكتب رمز العملة من ثلاثة حروف لاتينية، مثل EGP.";
                    return false;
                }

                value = text.ToUpperInvariant();
                return true;

            case SettingKeys.TaxEnabled:
                if (!bool.TryParse(text, out var enabled))
                {
                    error = "اكتب true أو false.";
                    return false;
                }

                value = enabled ? "true" : "false";
                return true;

            case SettingKeys.TaxRate:
                if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate)
                    || rate is < 0m or > MaxTaxRate
                    || rate * 100m != decimal.Truncate(rate * 100m))
                {
                    error = "اكتب نسبة من 0 إلى 100، بخانتين عشريتين على الأكثر.";
                    return false;
                }

                value = rate.ToString("0.##", CultureInfo.InvariantCulture);
                return true;

            case SettingKeys.BusinessDayStartHour:
                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
                    || hour > LastHour)
                {
                    error = "اكتب ساعة من 0 إلى 23.";
                    return false;
                }

                value = hour.ToString(CultureInfo.InvariantCulture);
                return true;

            default:
                error = "هذا الإعداد غير موجود.";
                return false;
        }
    }

    private static bool IsPhoneCharacter(char character) =>
        char.IsAsciiDigit(character) || character is '+' or ' ' or '-';
}
