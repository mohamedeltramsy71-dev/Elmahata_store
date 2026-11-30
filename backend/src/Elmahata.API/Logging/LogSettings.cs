namespace Elmahata.API.Logging;

public sealed class LogSettings
{
    public const string SectionName = "Logs";

    /// <summary>Relative to the application folder, unless it is a full path.</summary>
    public string Folder { get; set; } = "logs";

    /// <summary>Older log files are deleted.</summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>A day that reaches this size is not written to any further.</summary>
    public int FileSizeLimitMb { get; set; } = 100;

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Folder) && RetentionDays >= 1 && FileSizeLimitMb >= 1;
}
