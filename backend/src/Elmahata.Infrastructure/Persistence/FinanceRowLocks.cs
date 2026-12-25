using Elmahata.Application.Abstractions;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

public sealed class FinanceRowLocks(AppDbContext context) : IFinanceRowLocks
{
    public async Task ExpenseCategoryAsync(int branchId, int categoryId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(categoryId);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[ExpenseCategories] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {categoryId} AND [BranchId] = {branchId}",
            cancellationToken);
    }

    public async Task WalletMethodAsync(int paymentMethodId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(paymentMethodId);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[PaymentMethods] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {paymentMethodId}",
            cancellationToken);
    }

    public async Task WebRefundDueAsync(int branchId, long dueId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dueId);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[WebRefundDues] WITH (UPDLOCK, HOLDLOCK) WHERE [BranchId] = {branchId} AND [Id] = {dueId}",
            cancellationToken);
    }

    public async Task DrawerTerminalAsync(int terminalId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(terminalId);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[Terminals] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {terminalId}",
            cancellationToken);
    }

    public async Task ActivationAsync(int branchId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[FinanceActivations] WITH (UPDLOCK, HOLDLOCK) WHERE [BranchId] = {branchId}",
            cancellationToken);
    }

    public async Task<Employee> EmployeeAsync(int employeeId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        var employee = await context.Employees.FromSqlInterpolated(
                $"SELECT * FROM [dbo].[Employees] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {employeeId}")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return employee ?? throw new InvalidOperationException("Employee unavailable.");
    }

    public async Task<IReadOnlyDictionary<long, MoneyAccount>> AccountsAsync(
        int branchId, IEnumerable<long> accountIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        long[] ids = accountIds.Distinct().Order().ToArray();
        if (ids.Length == 0 || ids[0] <= 0)
        {
            throw new ArgumentException("Expected positive account IDs.", nameof(accountIds));
        }

        var accounts = new Dictionary<long, MoneyAccount>();
        foreach (long id in ids)
        {
            // Separate statements enforce the same lock order even for opposite transfers.
            var row = await context.MoneyAccounts.FromSqlInterpolated(
                    $"SELECT * FROM [dbo].[MoneyAccounts] WITH (UPDLOCK, HOLDLOCK) WHERE [BranchId] = {branchId} AND [Id] = {id}")
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (row is null || !row.IsActive)
            {
                throw new InvalidOperationException("Account unavailable.");
            }

            var tracked = context.ChangeTracker.Entries<MoneyAccount>().SingleOrDefault(e => e.Entity.Id == id);
            if (tracked is null)
            {
                context.Attach(row);
            }
            else
            {
                if (tracked.State != EntityState.Unchanged || tracked.Entity.BranchId != branchId)
                {
                    throw new InvalidOperationException("Unpersisted account change before locking.");
                }

                // A prior read in this scope can predate another transaction's commit.
                tracked.CurrentValues.SetValues(row);
                tracked.OriginalValues.SetValues(row);
                tracked.State = EntityState.Unchanged;
                row = tracked.Entity;
            }

            accounts.Add(id, row);
        }

        return accounts;
    }

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Finance locks require an active transaction.");
        }
    }
}
