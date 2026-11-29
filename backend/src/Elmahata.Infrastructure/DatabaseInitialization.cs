using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.Infrastructure;

public static class DatabaseInitialization
{
    public static async Task InitializeDatabaseAsync(
        this IServiceProvider services,
        bool applyMigrations,
        bool requireOwner,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();

        if (applyMigrations)
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Database.MigrateAsync(cancellationToken);
        }

        var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
        await seeder.SeedAsync(requireOwner, cancellationToken);
    }
}
