using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure.Time;

namespace Elmahata.IntegrationTests.Support;

/// <summary>The real time, which a test can move forward.</summary>
public sealed class TestClock : IClock
{
    private readonly SystemClock _clock = new();
    private TimeSpan _offset;

    public DateTime UtcNow => _clock.UtcNow + _offset;

    public void Advance(TimeSpan time) => _offset += time;

    public void Reset() => _offset = TimeSpan.Zero;
}
