using Elmahata.Infrastructure.Persistence;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class ConnectionStringPolicyTests
{
    private const string Base = "Server=unused;Database=unused;Trusted_Connection=True";

    [Theory]
    [InlineData("MultipleActiveResultSets=True")]
    [InlineData("multipleactiveresultsets=yes")]
    [InlineData("MultipleActiveResultSets=true")]
    [InlineData("Multiple Active Result Sets=True")]
    [InlineData("MultipleActiveResultSets = True ")]
    public void Mars_is_rejected(string setting)
    {
        Should.Throw<InvalidOperationException>(
            () => ConnectionStringPolicy.Validate($"{Base};{setting}"));
    }

    [Fact]
    public void Mars_is_rejected_wherever_it_appears_in_the_string()
    {
        Should.Throw<InvalidOperationException>(
            () => ConnectionStringPolicy.Validate("MultipleActiveResultSets=True;" + Base));
    }

    [Theory]
    [InlineData("")]
    [InlineData(";MultipleActiveResultSets=False")]
    [InlineData(";Multiple Active Result Sets=False")]
    public void Connection_string_without_mars_is_accepted(string setting)
    {
        Should.NotThrow(() => ConnectionStringPolicy.Validate(Base + setting));
    }

    [Fact]
    public void Empty_connection_string_is_rejected()
    {
        Should.Throw<ArgumentException>(() => ConnectionStringPolicy.Validate(" "));
    }
}
