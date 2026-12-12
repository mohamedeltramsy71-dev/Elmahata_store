namespace Elmahata.Application.Abstractions;

/// <summary>Serializes corrections to a sale invoice inside the caller's transaction.</summary>
public interface ISaleInvoiceLock
{
    Task AcquireAsync(long invoiceId, int branchId, CancellationToken cancellationToken = default);
}
