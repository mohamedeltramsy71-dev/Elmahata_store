using Elmahata.ArchitectureTests.Support;
using Elmahata.Domain.Common;
using Elmahata.Infrastructure.Time;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public class CodingRuleTests
{
    private static readonly string[] ClockReads =
    [
        "System.DateTime.get_Now",
        "System.DateTime.get_UtcNow",
        "System.DateTime.get_Today",
        "System.DateTimeOffset.get_Now",
        "System.DateTimeOffset.get_UtcNow",
    ];

    private static readonly string[] Roundings =
    [
        "System.Math.Round",
        "System.MathF.Round",
        "System.Decimal.Round",
    ];

    [Fact]
    public void Only_the_system_clock_reads_the_current_time()
    {
        FindOutside(typeof(SystemClock), ClockReads).ShouldBeEmpty();
    }

    [Fact]
    public void Only_money_rounds_values()
    {
        FindOutside(typeof(Money), Roundings).ShouldBeEmpty();
    }

    // Guards the two rules above: a scanner that finds nothing would make them pass silently.
    [Fact]
    public void Scanner_finds_the_allowed_calls()
    {
        CallScanner.Find(Layers.Infrastructure, ClockReads)
            .ShouldContain(call => call.CallerType == typeof(SystemClock).FullName);

        CallScanner.Find(Layers.Domain, Roundings)
            .ShouldContain(call => call.CallerType == typeof(Money).FullName);
    }

    private static List<CallSite> FindOutside(Type allowedType, string[] methods) =>
        Layers.All
            .SelectMany(assembly => CallScanner.Find(assembly, methods))
            .Where(call => call.CallerType != allowedType.FullName)
            .ToList();
}
