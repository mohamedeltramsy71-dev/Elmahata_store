using Elmahata.API.Services;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Elmahata.IntegrationTests.Support;

internal sealed class ExpiryCycleLog : ILogger<WebOrderExpiryWorker>
{
    private readonly List<IReadOnlyDictionary<string, object?>> _cycles = [];

    public int Warnings { get; private set; }
    public int Cycles => _cycles.Count;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Information or LogLevel.Warning;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (logLevel == LogLevel.Warning) Warnings++;
        if (eventId.Name == "WebOrderExpiryCycle" && state is IEnumerable<KeyValuePair<string, object?>> fields)
            _cycles.Add(fields.ToDictionary(field => field.Key, field => field.Value));
    }

    public void AssertCycle(int index, string stopReason, int batchesRead, int attempted, int succeeded, int needsRetry)
    {
        var fields = _cycles[index];
        fields.Keys.Order(StringComparer.Ordinal).ShouldBe(new[]
        {
            "Attempted", "BatchesRead", "ElapsedMs", "NeedsRetry", "StopReason", "Succeeded", "{OriginalFormat}",
        });
        fields["StopReason"].ShouldBe(stopReason);
        fields["BatchesRead"].ShouldBe(batchesRead);
        fields["Attempted"].ShouldBe(attempted);
        fields["Succeeded"].ShouldBe(succeeded);
        fields["NeedsRetry"].ShouldBe(needsRetry);
        fields["ElapsedMs"].ShouldBeOfType<double>().ShouldBeGreaterThanOrEqualTo(0);
    }
}
