namespace Elmahata.Application.Abstractions;

/// <summary>Serialize authentication mutations of one existing customer account.</summary>
public interface ICustomerAccountLock
{
    /// <summary>Acquire inside a transaction, before reading or changing its session/reset rows.</summary>
    Task AcquireAsync(int accountId, CancellationToken cancellationToken);
}
