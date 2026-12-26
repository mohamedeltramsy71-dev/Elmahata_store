using Elmahata.Application.WebStore;

namespace Elmahata.API.Services;

internal sealed class WebOrderExpiryWorker(IServiceScopeFactory scopes, ILogger<WebOrderExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunBatchAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "The web order expiry batch will retry.");
            }
        }
    }

    internal async Task RunBatchAsync(CancellationToken token)
    {
        await using var scan = scopes.CreateAsyncScope();
        var items = await scan.ServiceProvider.GetRequiredService<WebOrderLifecycle>().DueAsync(token);
        foreach (var item in items)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var branch = await scope.ServiceProvider.GetRequiredService<WebStoreIdentity>().BindWorkerAsync(item.BranchId, token);
                if (branch.IsFailure)
                {
                    logger.LogWarning("Could not bind the expiry worker to branch {BranchId}.", item.BranchId);
                    continue;
                }

                var result = await scope.ServiceProvider.GetRequiredService<WebOrderLifecycle>().ExpireAsync(item, token);
                if (result.IsFailure) logger.LogWarning("Expiry will retry for web order {OrderId}: {Code}", item.OrderId, result.Error.Code);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Expiry will retry for web order {OrderId}.", item.OrderId);
            }
        }
    }
}
