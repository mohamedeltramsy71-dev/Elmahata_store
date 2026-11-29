namespace Elmahata.Application.Settings;

/// <summary>The initial general settings. The owner can change them later.</summary>
public static class DefaultSettings
{
    public const string StoreName = "ELmahata Store";

    public static IReadOnlyDictionary<string, string> General { get; } = new Dictionary<string, string>
    {
        ["StoreName"] = StoreName,
        ["Currency"] = "EGP",
        ["TaxEnabled"] = "false",
        ["TaxRate"] = "0",
        ["BusinessDayStartHour"] = "0",
    };
}
