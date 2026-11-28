using Elmahata.Infrastructure.Persistence;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class ConnectionStringPolicyTests
{
    private const string Base = "Server=unused;Database=unused;Trusted_Connection=True";

    [Theory]
    [InlineData("MultipleActiveResultSets=True")]
    [InlineData("multipleactiveresultsets=yes")]
    public void Mars_is_rejected(string setting)
    {
        Should.Throw<InvalidOperationException>(
            () => ConnectionStringPolicy.Validate($"{Base};{setting}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(";MultipleActiveResultSets=False")]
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
