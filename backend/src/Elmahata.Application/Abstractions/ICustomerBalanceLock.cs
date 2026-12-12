namespace Elmahata.Application.Abstractions;

/// <summary>Serializes updates to one customer balance, including creation of a missing balance.</summary>
public interface ICustomerBalanceLock
{
    /// <summary>Acquires the lock until the caller's transaction ends.</summary>
    Task AcquireAsync(int customerId, int branchId, CancellationToken cancellationToken = default);
}
