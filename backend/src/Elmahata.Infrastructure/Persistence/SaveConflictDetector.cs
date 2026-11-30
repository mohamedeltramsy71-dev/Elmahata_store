using Elmahata.Application.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

internal sealed class SaveConflictDetector : ISaveConflictDetector
{
    // SQL Server error numbers.
    private const int DuplicateKeyInIndex = 2601;
    private const int DuplicateKeyInConstraint = 2627;

    public SaveConflict? Detect(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => SaveConflict.Concurrency,
        DbUpdateException
        {
            InnerException: SqlException { Number: DuplicateKeyInIndex or DuplicateKeyInConstraint },
        } => SaveConflict.DuplicateValue,
        _ => null,
    };
}
