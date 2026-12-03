namespace Elmahata.Application.Settings;

/// <summary>The only settings the shop has. Any other name is refused.</summary>
public static class SettingKeys
{
    public const string StoreName = "StoreName";
    public const string StorePhone = "StorePhone";
    public const string Currency = "Currency";
    public const string TaxEnabled = "TaxEnabled";
    public const string TaxRate = "TaxRate";
    public const string BusinessDayStartHour = "BusinessDayStartHour";

    public static IReadOnlyList<string> All { get; } =
    [
        StoreName,
        StorePhone,
        Currency,
        TaxEnabled,
        TaxRate,
        BusinessDayStartHour,
    ];

    /// <summary>The name as the API writes it, such as "taxRate".</summary>
    public static string ToField(string key) => char.ToLowerInvariant(key[0]) + key[1..];

    /// <summary>The setting a name stands for, in any letter case, or null.</summary>
    public static string? Find(string name) =>
        All.FirstOrDefault(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));
}
