namespace Elmahata.Domain.Common;

/// <summary>
/// Marks an entity that is hidden instead of being physically deleted.
/// Users never implement this: they are deactivated.
/// </summary>
public interface ISoftDelete
{
    bool IsDeleted { get; set; }

    DateTime? DeletedAtUtc { get; set; }
}
