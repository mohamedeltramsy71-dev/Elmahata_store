using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

public class TestDatabaseGuardTests
{
    [Theory]
    [InlineData("Server=unused;Database=Elmahata")]
    [InlineData("Server=unused;Database=Elmahata_Test_Copy")]
    [InlineData("Server=unused")]
    public void Other_databases_are_refused(string connectionString)
    {
        Should.Throw<InvalidOperationException>(
            () => TestDatabaseGuard.EnsureTestDatabase(connectionString));
    }

    [Fact]
    public void Test_database_is_accepted()
    {
        Should.NotThrow(
            () => TestDatabaseGuard.EnsureTestDatabase("Server=unused;Database=Elmahata_Test"));
    }
}
