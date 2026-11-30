using Elmahata.Application.Idempotency;

namespace Elmahata.API.Idempotency;

/// <summary>Removes the expired keys when the application starts, and then once a day.</summary>
internal sealed partial class IdempotencyCleanupService : BackgroundService
{
    private const string EnabledKey = "Idempotency:CleanupEnabled";

    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _configuration;
    private readonly ILogger<IdempotencyCleanupService> _logger;

    public IdempotencyCleanupService(
        IServiceScopeFactory scopes,
        IConfiguration configuration,
        ILogger<IdempotencyCleanupService> logger)
    {
        _scopes = scopes;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // On by default. The integration tests turn it off, so nothing changes their data.
        if (!_configuration.GetValue(EnabledKey, true))
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);

        do
        {
            await CleanAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CleanAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IdempotencyService>()
                .DeleteExpiredAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failure must not stop the application. The next run tries again.
            LogFailure(_logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Removing the expired idempotency keys failed.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
