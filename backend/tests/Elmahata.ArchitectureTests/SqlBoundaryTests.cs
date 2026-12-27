using Elmahata.ArchitectureTests.Support;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public sealed class SqlBoundaryTests
{
    [Fact]
    public void Raw_sql_and_direct_commands_are_limited_to_reviewed_call_sites()
    {
        const string facade = "Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.";
        const string query = "Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.";
        string[] methods =
        [
            facade + "ExecuteSqlRaw", facade + "ExecuteSqlRawAsync", facade + "SqlQueryRaw",
            query + "FromSqlRaw", facade + "GetDbConnection",
            "System.Data.Common.DbConnection.CreateCommand", "System.Data.Common.DbCommand.set_CommandText",
            "System.Data.IDbConnection.CreateCommand", "System.Data.IDbCommand.set_CommandText",
            "Microsoft.Data.SqlClient.SqlConnection.CreateCommand",
            "Microsoft.Data.SqlClient.SqlCommand..ctor", "Microsoft.Data.SqlClient.SqlCommand.set_CommandText",
            "System.Data.SqlClient.SqlConnection.CreateCommand",
            "System.Data.SqlClient.SqlCommand..ctor", "System.Data.SqlClient.SqlCommand.set_CommandText",
        ];
        var actual = Layers.All.SelectMany(assembly => CallScanner.Find(assembly, methods))
            .Select(call => $"{call.CallerType}|{call.Method}").Order(StringComparer.Ordinal).ToArray();
        const string numbers = "Elmahata.Infrastructure.Numbering.DocumentNumberService|";
        string[] expected =
        [
            numbers + facade + "GetDbConnection",
            numbers + "System.Data.Common.DbCommand.set_CommandText",
            numbers + "System.Data.Common.DbConnection.CreateCommand",
            "Elmahata.Infrastructure.Persistence.DatabasePing|" + facade + "ExecuteSqlRawAsync",
        ];
        actual.ShouldBe(expected.Order(StringComparer.Ordinal).ToArray());
    }
}
