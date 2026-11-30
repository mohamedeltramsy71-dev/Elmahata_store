using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

internal sealed class DatabasePing : IDatabasePing
{
    private readonly AppDbContext _context;

    public DatabasePing(AppDbContext context)
    {
        _context = context;
    }

    // A query, because a pooled connection can open while the server is already gone.
    public Task PingAsync(CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
}
