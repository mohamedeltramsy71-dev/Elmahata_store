using System.Data;
using System.Data.Common;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Numbering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Elmahata.Infrastructure.Numbering;

/// <summary>
/// One statement adds one to the sequence and returns the new value, so two callers can never
/// get the same number. The row stays locked until the transaction ends, which makes the
/// callers of one branch and type take their numbers one after the other.
/// This is SQL Server syntax, which is why it lives here and not in the application.
/// </summary>
public sealed class DocumentNumberService : IDocumentNumberService
{
    private const string NextNumberSql =
        "UPDATE [DocumentSequences] SET [LastNumber] = [LastNumber] + 1 " +
        "OUTPUT INSERTED.[LastNumber], INSERTED.[Prefix], INSERTED.[Year] " +
        "WHERE [BranchId] = @branchId AND [DocType] = @docType AND [Year] = @year";

    private readonly IAppDbContext _context;

    public DocumentNumberService(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<DocumentNumber> NextAsync(
        int branchId,
        DocumentType documentType,
        CancellationToken cancellationToken = default)
    {
        var transaction = _context.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "A document number can only be taken inside a transaction.");

        await using var command = _context.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = NextNumberSql;
        AddParameter(command, "@branchId", DbType.Int32, branchId);
        AddParameter(command, "@docType", DbType.Byte, (byte)documentType);
        AddParameter(command, "@year", DbType.Int16, DefaultDocumentSequences.ContinuousYear);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException(
                $"Branch {branchId} has no numbering for {documentType}.");
        }

        var number = reader.GetInt64(0);
        var prefix = reader.IsDBNull(1) ? null : reader.GetString(1);
        var year = reader.GetInt16(2);

        return new DocumentNumber(number, DocumentNumberFormat.Format(prefix, year, number));
    }

    private static void AddParameter(DbCommand command, string name, DbType type, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
