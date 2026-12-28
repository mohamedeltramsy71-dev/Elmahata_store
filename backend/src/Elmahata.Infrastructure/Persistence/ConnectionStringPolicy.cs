using Microsoft.Data.SqlClient;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>Rules every database connection string must follow.</summary>
public static class ConnectionStringPolicy
{
    public static void Validate(string connectionString, bool requireVerifiedTransport = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        SqlConnectionStringBuilder builder;
        try { builder = new SqlConnectionStringBuilder(connectionString); }
        catch (ArgumentException) { throw new InvalidOperationException("ConnectionStrings:Default has invalid syntax."); }
        catch (FormatException) { throw new InvalidOperationException("ConnectionStrings:Default has invalid syntax."); }

        if (builder.MultipleActiveResultSets)
        {
            throw new InvalidOperationException(
                "MultipleActiveResultSets must be disabled because it turns off transaction savepoints.");
        }
        if (requireVerifiedTransport)
        {
            var errors = GetTransportErrors(builder);
            if (errors.Count != 0)
                throw new InvalidOperationException(string.Join(" ", errors));
        }
    }

    public static IReadOnlyList<string> GetTransportErrors(SqlConnectionStringBuilder sql)
    {
        var errors = new List<string>();
        if (sql.Encrypt != SqlConnectionEncryptOption.Mandatory && sql.Encrypt != SqlConnectionEncryptOption.Strict)
            errors.Add("ConnectionStrings:Default must require SQL encryption (Encrypt=True or Strict).");
        if (sql.TrustServerCertificate)
            errors.Add("ConnectionStrings:Default must use TrustServerCertificate=False.");
        if (sql.PersistSecurityInfo)
            errors.Add("ConnectionStrings:Default must use PersistSecurityInfo=False.");
        if (sql.DataSource.TrimStart().StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase))
            errors.Add("ConnectionStrings:Default must not use LocalDB in a deployed environment.");
        return errors;
    }
}
