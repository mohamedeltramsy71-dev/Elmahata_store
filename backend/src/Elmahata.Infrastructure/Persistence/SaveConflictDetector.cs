using Elmahata.Application.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

internal sealed class SaveConflictDetector : ISaveConflictDetector
{
    // SQL Server error numbers.
    private const int DuplicateKeyInIndex = 2601;
    private const int DuplicateKeyInConstraint = 2627;
    private const int Deadlock = 1205;
    private const int LockTimeout = 1222;

    public SaveConflict? Detect(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => SaveConflict.Concurrency,
        SqlException { Number: Deadlock or LockTimeout }
            or DbUpdateException { InnerException: SqlException { Number: Deadlock or LockTimeout } }
            or InvalidOperationException
            {
                InnerException: SqlException { Number: Deadlock or LockTimeout }
                    or DbUpdateException { InnerException: SqlException { Number: Deadlock or LockTimeout } },
            }
            => SaveConflict.LockConflict,
        DbUpdateException
        {
            InnerException: SqlException { Number: DuplicateKeyInIndex or DuplicateKeyInConstraint },
        } => SaveConflict.DuplicateValue,
        _ => null,
    };
}
