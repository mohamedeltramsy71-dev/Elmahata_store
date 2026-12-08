namespace Elmahata.Application.Abstractions;

/// <summary>
/// Locks serial numbers until the current transaction ends, so that two requests cannot
/// register the same number, or one number written in two columns, at the same time. A number
/// that is not saved yet is locked too. Serial numbers are locked before any stock row.
/// </summary>
public interface ISerialLock
{
    /// <exception cref="InvalidOperationException">There is no transaction.</exception>
    Task LockAsync(IEnumerable<string> serials, CancellationToken cancellationToken = default);
}
