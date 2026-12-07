using Elmahata.Application.Stock;

namespace Elmahata.Application.Abstractions;

/// <summary>
/// Locks stock rows until the current transaction ends, so that operations on the same rows
/// run one at a time. The rows are locked in the fixed order of <see cref="StockLockOrder"/>,
/// whatever the order they are given in, and a row that does not exist yet is locked too.
/// </summary>
public interface IStockRowLock
{
    /// <exception cref="InvalidOperationException">There is no transaction.</exception>
    Task LockAsync(IEnumerable<StockLockTarget> targets, CancellationToken cancellationToken = default);
}
