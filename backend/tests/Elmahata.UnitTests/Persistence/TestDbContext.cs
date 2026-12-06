using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Interceptors;
using Elmahata.UnitTests.Fakes;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.UnitTests.Persistence;

/// <summary>A context with the real interceptors that never opens a database connection.</summary>
internal static class TestDbContext
{
    public static readonly DateTime Now = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    public static AppDbContext Create(FakeCurrentUser? user = null)
    {
        var currentUser = user ?? new FakeCurrentUser();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .AddInterceptors(
                new AuditInterceptor(new FakeClock(Now), currentUser),
                new AppendOnlyGuard(),
                new ClosedShiftGuard(),
                new ClosedStockCountGuard(),
                new SuppressSaveInterceptor())
            .Options;

        return new AppDbContext(options, currentUser);
    }
}
