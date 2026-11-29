namespace Elmahata.Application.Abstractions;

public interface IUserLock
{
    /// <summary>
    /// Locks the user until the current transaction ends, so that sign in operations
    /// on one account run one at a time. It must be called inside a transaction.
    /// </summary>
    Task AcquireAsync(int userId, CancellationToken cancellationToken = default);
}
