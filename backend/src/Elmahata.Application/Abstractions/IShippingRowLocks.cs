namespace Elmahata.Application.Abstractions;

/// <summary>
/// Acquires shipping locks within the caller's transaction. Lock orders before settlements,
/// and carrier balances after customer balances and before money accounts.
/// </summary>
public interface IShippingRowLocks
{
    Task RatesAsync(int companyId, int governorateId, CancellationToken cancellationToken);
    Task DirectoryAsync(int companyId, int governorateId, CancellationToken cancellationToken);
    Task OrdersAsync(int branchId, IEnumerable<long> orderIds, CancellationToken cancellationToken);
    Task WebOrdersAsync(int branchId, IEnumerable<long> orderIds, CancellationToken cancellationToken);
    Task SettlementsAsync(int branchId, IEnumerable<long> settlementIds, CancellationToken cancellationToken);
    Task CarrierBalanceAsync(int companyId, int branchId, CancellationToken cancellationToken);
}
