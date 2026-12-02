namespace Elmahata.Application.Settings;

/// <summary>
/// The settings a branch works with: its own values, and the general ones for the rest.
/// With no branch they are the general settings. "Overridden" names what the branch sets itself.
/// </summary>
public sealed record SettingsDetails(
    int? BranchId,
    string StoreName,
    string? StorePhone,
    string Currency,
    bool TaxEnabled,
    decimal TaxRate,
    byte BusinessDayStartHour,
    IReadOnlyList<string> Overridden);
