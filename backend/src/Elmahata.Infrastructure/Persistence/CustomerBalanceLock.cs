using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <inheritdoc />
public sealed class CustomerBalanceLock : ICustomerBalanceLock
{
    private readonly AppDbContext _context;

    public CustomerBalanceLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task AcquireAsync(int customerId, int branchId, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The customer balance can only be locked inside a transaction.");
        }

        await _context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[CustomerBranchBalances] WITH (UPDLOCK, HOLDLOCK) WHERE [CustomerId] = {customerId} AND [BranchId] = {branchId}",
            cancellationToken);
    }
}
