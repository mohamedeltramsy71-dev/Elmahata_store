using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Respawn;
using Respawn.Graph;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Runs the application against a test database that is rebuilt for every test run.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>The oldest client the application under test accepts, and what its clients send.</summary>
    public const string MinClientVersion = "1.5.0";

    // Never open SQL in transport-only hosts. Startup validates the secure shape;
    // an accidental database operation fails against this unreachable loopback endpoint.
    internal const string TransportOnlyConnectionString =
        "Server=tcp:127.0.0.1,1;Database=Elmahata_TransportOnly_Test;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=1";

    private const string ConnectionStringVariable = "ConnectionStrings__Default";

    // Used on a developer machine. The build server sets the environment variable.
    private const string LocalConnectionString =
        @"Server=.\SQLEXPRESS;Database=Elmahata_Test;Trusted_Connection=True;TrustServerCertificate=True";

    private readonly string _signingKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    private readonly string _piiEncryptionKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

    private string _connectionString = string.Empty;
    private Respawner? _respawner;

    public TestCurrentUser CurrentUser { get; } = new();

    public TestClock Clock { get; } = new();

    /// <summary>A new folder for every run, removed at its end.</summary>
    public string LogFolder { get; } = Path.Combine(Path.GetTempPath(), $"elmahata-logs-{Guid.NewGuid():N}");

    /// <summary>Generated for every run, so no password is stored in the repository.</summary>
    public string OwnerPassword { get; } = $"Aa1-{Guid.NewGuid():N}";

    public async ValueTask InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;

        // Read before any connection is opened, and checked before anything is deleted:
        // this is the string the application really uses.
        _connectionString = database.GetConnectionString()
            ?? throw new InvalidOperationException("The test connection string is missing.");
        TestDatabaseGuard.EnsureTestDatabase(_connectionString);

        await database.EnsureDeletedAsync();
        await database.MigrateAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(
            connection,
            new RespawnerOptions { TablesToIgnore = [new Table("__EFMigrationsHistory")] });
    }

    /// <summary>Empties every table, resets the clock and makes the current user anonymous again.</summary>
    public async Task ResetAsync()
    {
        if (_respawner is null)
        {
            throw new InvalidOperationException("The test database is not initialized.");
        }

        CurrentUser.Reset();
        Clock.Reset();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await _respawner.ResetAsync(connection);
    }

    public override async ValueTask DisposeAsync()
    {
        // The log files are closed together with the application.
        await base.DisposeAsync();

        try
        {
            if (Directory.Exists(LogFolder))
            {
                Directory.Delete(LogFolder, recursive: true);
            }
        }
        catch (IOException)
        {
            // A file that is still locked stays in the temporary folder, which does no harm.
        }
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add("X-Client-Version", MinClientVersion);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString =
            Environment.GetEnvironmentVariable(ConnectionStringVariable) ?? LocalConnectionString;

        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["Jwt:SigningKey"] = _signingKey,
                ["Security:PiiEncryptionKey"] = _piiEncryptionKey,
                ["Seed:Enabled"] = "false",
                // Tests never use a developer or production Data Protection ring.
                ["DataProtection:KeyDirectory"] = "",
                ["DataProtection:ApplicationName"] = "",
                ["DataProtection:CertificatePath"] = "",
                ["DataProtection:CertificatePassword"] = "",
                // Never inherit real delivery credentials or OAuth configuration in tests.
                ["WebCustomerProof:Email:Endpoint"] = "",
                ["WebCustomerProof:Email:AllowedHost"] = "",
                ["WebCustomerProof:Email:BearerToken"] = "",
                ["WebCustomerProof:Phone:Endpoint"] = "",
                ["WebCustomerProof:Phone:AllowedHost"] = "",
                ["WebCustomerProof:Phone:BearerToken"] = "",
                ["WebContactDelivery:Endpoint"] = "",
                ["WebContactDelivery:AllowedHost"] = "",
                ["WebContactDelivery:BearerToken"] = "",
                ["WebGoogle:ClientId"] = "",
                ["Api:MinClientVersion"] = MinClientVersion,
                ["Logs:Folder"] = LogFolder,
                // Nothing changes the data behind the tests. The cleanup has its own test.
                ["Idempotency:CleanupEnabled"] = "false",
                // All tests share one address. The limits have their own tests.
                ["RateLimits:LoginPerMinute"] = "100000",
                ["RateLimits:RefreshPerMinute"] = "100000",
                ["RateLimits:GeneralPerMinute"] = "100000",
                ["RateLimits:IdentityPerMinute"] = "100000",
                ["Seed:Owner:FullName"] = "Test Owner",
                ["Seed:Owner:UserName"] = "Owner",
                ["Seed:Owner:Password"] = OwnerPassword,
            }));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICurrentUser>();
            services.AddSingleton<ICurrentUser>(provider => new RequestAwareCurrentUser(
                provider.GetRequiredService<IHttpContextAccessor>(),
                CurrentUser));
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);

            // Endpoints that exist only to test authorization.
            services.AddControllers().AddApplicationPart(typeof(AccessProbeController).Assembly);
        });
    }
}
