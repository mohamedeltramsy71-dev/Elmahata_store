using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>
/// Locks the key range of each number in both serial indexes with UPDLOCK and HOLDLOCK. The range
/// is held even when no row has the number yet. The numbers are locked in one fixed order.
/// </summary>
public sealed class SerialLock : ISerialLock
{
    private readonly AppDbContext _context;

    public SerialLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task LockAsync(IEnumerable<string> serials, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serials);

        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Serial numbers can only be locked inside a transaction.");
        }

        var ordered = serials
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var serial in ordered)
        {
            await _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [ProductUnits] WITH (UPDLOCK, HOLDLOCK) WHERE [Serial1] = {serial}",
                cancellationToken);
            await _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [ProductUnits] WITH (UPDLOCK, HOLDLOCK) WHERE [Serial2] = {serial} AND [Serial2] IS NOT NULL",
                cancellationToken);
        }
    }
}
