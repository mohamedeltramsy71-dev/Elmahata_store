using Elmahata.Domain.Finance;

namespace Elmahata.Application.Abstractions;

/// <summary>Acquire each resource class once in the caller's transaction, before document numbering.</summary>
public interface IFinanceRowLocks
{
    Task ActivationAsync(int branchId, CancellationToken cancellationToken);

    Task WebRefundDueAsync(int branchId, long dueId, CancellationToken cancellationToken);

    Task DrawerTerminalAsync(int terminalId, CancellationToken cancellationToken);

    Task WalletMethodAsync(int paymentMethodId, CancellationToken cancellationToken);

    Task ExpenseCategoryAsync(int branchId, int categoryId, CancellationToken cancellationToken);

    Task<Employee> EmployeeAsync(int employeeId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<long, MoneyAccount>> AccountsAsync(
        int branchId, IEnumerable<long> accountIds, CancellationToken cancellationToken);
}
