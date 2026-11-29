using Microsoft.Data.SqlClient;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>Rules every database connection string must follow.</summary>
public static class ConnectionStringPolicy
{
    public static void Validate(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var builder = new SqlConnectionStringBuilder(connectionString);

        if (builder.MultipleActiveResultSets)
        {
            throw new InvalidOperationException(
                "MultipleActiveResultSets must be disabled because it turns off transaction savepoints.");
        }
    }
}
