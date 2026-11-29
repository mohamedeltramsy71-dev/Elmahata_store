using Elmahata.Domain.Branches;

namespace Elmahata.Domain.Settings;

public class AppSetting
{
    public int Id { get; set; }

    /// <summary>Null means the setting applies to every branch.</summary>
    public int? BranchId { get; set; }

    public Branch? Branch { get; set; }

    public string Key { get; set; } = string.Empty;

    public string? Value { get; set; }
}
