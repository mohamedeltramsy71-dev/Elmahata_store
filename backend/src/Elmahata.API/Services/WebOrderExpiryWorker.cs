using System.Diagnostics;
using Elmahata.Application.WebStore;

namespace Elmahata.API.Services;

internal sealed class WebOrderExpiryWorker(IServiceScopeFactory scopes, ILogger<WebOrderExpiryWorker> logger) : BackgroundService
{
    private const int MaxBatchesPerCycle = 5;
    private static readonly TimeSpan CycleBudget = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "The web order expiry cycle will retry.");
            }
        }
    }

    internal async Task RunCycleAsync(CancellationToken token)
    {
        long started = Stopwatch.GetTimestamp();
        var attempted = new HashSet<WebOrderExpiry>();
        for (int batch = 0; batch < MaxBatchesPerCycle && Stopwatch.GetElapsedTime(started) < CycleBudget; batch++)
        {
            token.ThrowIfCancellationRequested();
            var items = await ReadBatchAsync(token);
            bool progressed = false;

            foreach (var item in items)
            {
                token.ThrowIfCancellationRequested();
                if (Stopwatch.GetElapsedTime(started) >= CycleBudget) return;
                if (attempted.Add(item) && await TryExpireAsync(item, token)) progressed = true;
            }

            if (!progressed || items.Count < WebOrderLifecycle.ExpiryBatchSize) return;
        }
    }

    private async Task<IReadOnlyList<WebOrderExpiry>> ReadBatchAsync(CancellationToken token)
    {
        await using var scan = scopes.CreateAsyncScope();
        return await scan.ServiceProvider.GetRequiredService<WebOrderLifecycle>().DueAsync(token);
    }

    private async Task<bool> TryExpireAsync(WebOrderExpiry item, CancellationToken token)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var branch = await scope.ServiceProvider.GetRequiredService<WebStoreIdentity>().BindWorkerAsync(item.BranchId, token);
            if (branch.IsFailure)
            {
                logger.LogWarning("Could not bind the expiry worker to branch {BranchId}.", item.BranchId);
                return false;
            }

            var result = await scope.ServiceProvider.GetRequiredService<WebOrderLifecycle>().ExpireAsync(item, token);
            if (result.IsSuccess) return true;
            logger.LogWarning("Expiry will retry for web order {OrderId}: {Code}", item.OrderId, result.Error.Code);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Expiry will retry for web order {OrderId}.", item.OrderId);
        }

        return false;
    }
}
