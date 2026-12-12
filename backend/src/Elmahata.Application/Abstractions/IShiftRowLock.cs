namespace Elmahata.Application.Abstractions;

/// <summary>Serializes shift closing with financial writes in that shift.</summary>
public interface IShiftRowLock
{
    /// <summary>Acquires the lock until the caller's transaction ends.</summary>
    Task AcquireAsync(long shiftId, CancellationToken cancellationToken = default);
}
