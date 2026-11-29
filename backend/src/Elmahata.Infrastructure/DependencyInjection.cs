using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Interceptors;
using Elmahata.Infrastructure.Persistence.Seeding;
using Elmahata.Infrastructure.Security;
using Elmahata.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
        AddTokens(services);
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<AppendOnlyGuard>();
        services.AddScoped<ClosedShiftGuard>();
        services.AddDbContext<AppDbContext>(ConfigureDatabase);
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<DatabaseSeeder>();

        return services;
    }

    private static void AddTokens(IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<JwtSettings>, JwtSettingsValidator>();
        services.AddOptions<JwtSettings>()
            .Configure<IConfiguration>((settings, configuration) =>
            {
                var section = configuration.GetSection(JwtSettings.SectionName);

                settings.SigningKey = section[nameof(JwtSettings.SigningKey)] ?? string.Empty;
                settings.Issuer = section[nameof(JwtSettings.Issuer)] ?? settings.Issuer;
                settings.Audience = section[nameof(JwtSettings.Audience)] ?? settings.Audience;
            })
            .ValidateOnStart();
        services.AddSingleton<ITokenService, JwtTokenService>();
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
