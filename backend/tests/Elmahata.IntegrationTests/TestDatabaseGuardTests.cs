using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

public class TestDatabaseGuardTests
{
    [Theory]
    [InlineData("Server=unused;Database=Elmahata")]
    [InlineData("Server=unused;Database=Elmahata_Test_Copy")]
    [InlineData("Server=unused;Database=Elmahata_test")]
    [InlineData("Server=unused;Initial Catalog=Elmahata")]
    [InlineData("Server=unused")]
    public void Other_databases_are_refused(string connectionString)
    {
        Should.Throw<InvalidOperationException>(
            () => TestDatabaseGuard.EnsureTestDatabase(connectionString));
    }

    [Theory]
    [InlineData("Server=unused;Database=Elmahata_Test")]
    [InlineData("Server=unused;Initial Catalog=Elmahata_Test")]
    public void Test_database_is_accepted(string connectionString)
    {
        Should.NotThrow(() => TestDatabaseGuard.EnsureTestDatabase(connectionString));
    }
}
