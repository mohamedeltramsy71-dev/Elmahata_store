using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Interceptors;
using Elmahata.Infrastructure.Persistence.Seeding;
using Elmahata.Infrastructure.Security;
using Elmahata.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.Infrastructure;

public static class DependencyInjection
{
    private const string ConnectionStringName = "Default";

    /// <summary>Registers the infrastructure services. The host must register the current user.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<AppendOnlyGuard>();
        services.AddScoped<ClosedShiftGuard>();
        services.AddDbContext<AppDbContext>(ConfigureDatabase);
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<DatabaseSeeder>();

        return services;
    }

    // The configuration is read when a context is created, so the host can still override it.
    private static void ConfigureDatabase(IServiceProvider provider, DbContextOptionsBuilder options)
    {
        var connectionString = provider
            .GetRequiredService<IConfiguration>()
            .GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"The connection string '{ConnectionStringName}' is not configured.");

        ConnectionStringPolicy.Validate(connectionString);

        options
            .UseSqlServer(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<AuditInterceptor>(),
                provider.GetRequiredService<AppendOnlyGuard>(),
                provider.GetRequiredService<ClosedShiftGuard>());
    }
}
