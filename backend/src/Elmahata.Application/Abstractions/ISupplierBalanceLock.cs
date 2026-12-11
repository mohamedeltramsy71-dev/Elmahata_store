namespace Elmahata.Application.Abstractions;

public interface ISupplierBalanceLock
{
    /// <summary>
    /// Locks the supplier's branch balance row (or range if not yet created) until the
    /// current transaction ends. Must be called inside a transaction.
    /// </summary>
    Task AcquireAsync(int supplierId, int branchId, CancellationToken cancellationToken = default);
}
