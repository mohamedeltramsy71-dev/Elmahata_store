using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>
/// Locks a user row by updating it without changing it. The database keeps the lock
/// until the transaction ends.
/// </summary>
public sealed class UserRowLock : IUserLock
{
    private readonly AppDbContext _context;

    public UserRowLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task AcquireAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A user can only be locked inside a transaction.");
        }

        await _context.Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(user => user.FailedLoginCount, user => user.FailedLoginCount),
                cancellationToken);
    }
}
