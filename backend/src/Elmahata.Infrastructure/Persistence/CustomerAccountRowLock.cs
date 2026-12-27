using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

public sealed class CustomerAccountRowLock(AppDbContext context) : ICustomerAccountLock
{
    public async Task AcquireAsync(int accountId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(accountId);
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A customer account can only be locked inside a transaction.");
        }

        // Parameterized, read-only lock on the existing account PK. No row or schema change.
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[CustomerAccounts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {accountId}",
            cancellationToken);
    }
}
