using Microsoft.Data.SqlClient;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Protects real data: the tests delete everything in the database they use.</summary>
public static class TestDatabaseGuard
{
    private const string RequiredSuffix = "_Test";

    public static void EnsureTestDatabase(string connectionString)
    {
        var database = new SqlConnectionStringBuilder(connectionString).InitialCatalog;

        if (!database.EndsWith(RequiredSuffix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Tests refuse to use the database '{database}': its name must end with '{RequiredSuffix}'.");
        }
    }
}
