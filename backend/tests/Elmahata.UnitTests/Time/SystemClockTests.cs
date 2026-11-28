using Elmahata.Infrastructure.Time;
using Shouldly;

namespace Elmahata.UnitTests.Time;

public class SystemClockTests
{
    [Fact]
    public void UtcNow_is_in_utc()
    {
        new SystemClock().UtcNow.Kind.ShouldBe(DateTimeKind.Utc);
    }
}
