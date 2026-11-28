using Elmahata.Application.Abstractions;

namespace Elmahata.UnitTests.Fakes;

/// <summary>A clock that tests can set to any moment.</summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTime utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTime UtcNow { get; set; }
}
