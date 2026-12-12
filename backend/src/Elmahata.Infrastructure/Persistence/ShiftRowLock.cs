using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <inheritdoc />
public sealed class ShiftRowLock : IShiftRowLock
{
    private readonly AppDbContext _context;

    public ShiftRowLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task AcquireAsync(long shiftId, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The shift can only be locked inside a transaction.");
        }

        await _context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[Shifts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {shiftId}",
            cancellationToken);
    }
}
