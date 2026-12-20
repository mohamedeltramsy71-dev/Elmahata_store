namespace Elmahata.Application.Abstractions;

/// <summary>Acquire company, machine, original top-up, then closures by business date in the caller's transaction.</summary>
public interface IServiceProviderRowLocks
{
    Task CompanyAsync(int branchId, long companyId, bool exclusive, CancellationToken cancellationToken);
    Task MachineAsync(int branchId, long machineId, CancellationToken cancellationToken);
    Task TopUpAsync(int branchId, long machineId, DateOnly date, long topUpId, CancellationToken cancellationToken);
    Task ClosuresAsync(int branchId, long machineId, IEnumerable<DateOnly> dates, CancellationToken cancellationToken);
}
