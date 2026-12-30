using System.Diagnostics;
using Elmahata.Application.WebStore;

namespace Elmahata.API.Services;

internal sealed partial class WebOrderExpiryWorker(IServiceScopeFactory scopes, ILogger<WebOrderExpiryWorker> logger) : BackgroundService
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
        int batchesRead = 0;
        int succeeded = 0;
        int needsRetry = 0;
        string stopReason = "batch_limit";
        try
        {
            for (int batch = 0; batch < MaxBatchesPerCycle; batch++)
            {
                if (Stopwatch.GetElapsedTime(started) >= CycleBudget)
                {
                    stopReason = "time_budget";
                    return;
                }

                token.ThrowIfCancellationRequested();
                var items = await ReadBatchAsync(token);
                batchesRead++;
                if (items.Count == 0)
                {
                    stopReason = "no_due_orders";
                    return;
                }

                int succeededBefore = succeeded;
                foreach (var item in items)
                {
                    token.ThrowIfCancellationRequested();
                    if (Stopwatch.GetElapsedTime(started) >= CycleBudget)
                    {
                        stopReason = "time_budget";
                        return;
                    }

                    if (!attempted.Add(item)) continue;
                    if (await TryExpireAsync(item, token)) succeeded++;
                    else needsRetry++;
                }

                if (succeeded == succeededBefore)
                {
                    stopReason = "no_progress";
                    return;
                }

                if (items.Count < WebOrderLifecycle.ExpiryBatchSize)
                {
                    stopReason = "partial_batch";
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            stopReason = "cancelled";
            throw;
        }
        catch
        {
            stopReason = "scan_failed";
            throw;
        }
        finally
        {
            if (attempted.Count > 0 || stopReason != "no_due_orders")
                LogCycle(logger, stopReason, batchesRead, attempted.Count, succeeded, needsRetry,
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    [LoggerMessage(EventName = "WebOrderExpiryCycle", Level = LogLevel.Information,
        Message = "Web order expiry cycle stopped ({StopReason}). Read {BatchesRead} batches, attempted {Attempted}, succeeded {Succeeded}, needs retry {NeedsRetry}, elapsed {ElapsedMs} ms.")]
    private static partial void LogCycle(ILogger logger, string stopReason, int batchesRead, int attempted,
        int succeeded, int needsRetry, double elapsedMs);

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
