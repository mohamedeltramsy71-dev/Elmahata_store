namespace Elmahata.Domain.Common;

/// <summary>
/// Base type for entities that track who created and last updated them.
/// Values are filled centrally when changes are saved, never by business code.
/// </summary>
public abstract class AuditableEntity
{
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Null when the row was created by the system (for example, seeding).</summary>
    public int? CreatedById { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UpdatedById { get; set; }
}
