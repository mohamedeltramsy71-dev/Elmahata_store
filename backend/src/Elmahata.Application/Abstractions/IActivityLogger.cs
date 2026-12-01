using Elmahata.Application.Activity;

namespace Elmahata.Application.Abstractions;

/// <summary>Records sensitive operations.</summary>
public interface IActivityLogger
{
    /// <summary>
    /// Adds a record without saving it. The next save of the operation stores both,
    /// so there is never a change without its record, or a record without its change.
    /// </summary>
    void Add(ActivityEntry entry);
}
