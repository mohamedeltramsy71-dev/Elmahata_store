using Elmahata.API.Services;
using Elmahata.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class ExpiryWorkerTelemetryTests
{
    [Fact]
    public async Task Cycle_summary_distinguishes_a_scan_failure_from_cancellation()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var log = new ExpiryCycleLog();
        using var worker = new WebOrderExpiryWorker(services.GetRequiredService<IServiceScopeFactory>(), log);

        // There is no lifecycle service in this host, so the scan fails before any order is attempted.
        await Should.ThrowAsync<InvalidOperationException>(() => worker.RunCycleAsync(TestContext.Current.CancellationToken));
        await Should.ThrowAsync<OperationCanceledException>(() => worker.RunCycleAsync(new CancellationToken(canceled: true)));

        log.Cycles.ShouldBe(2);
        log.AssertCycle(0, "scan_failed", batchesRead: 0, attempted: 0, succeeded: 0, needsRetry: 0);
        log.AssertCycle(1, "cancelled", batchesRead: 0, attempted: 0, succeeded: 0, needsRetry: 0);
    }
}
