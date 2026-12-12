using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

public sealed class SaleInvoiceLock : ISaleInvoiceLock
{
    private readonly AppDbContext _context;

    public SaleInvoiceLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task AcquireAsync(long invoiceId, int branchId, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A sale correction requires a transaction.");
        }

        await _context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [SaleInvoices] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {invoiceId} AND [BranchId] = {branchId}",
            cancellationToken);
    }
}
