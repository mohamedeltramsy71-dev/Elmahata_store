using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebRequestResult(long ResourceId, int StatusCode);

/// <summary>Commits the operation and its replay reference in one transaction.</summary>
/// <remarks>The operation uses the caller's scoped context. Dispose that scope after a rollback.</remarks>
public sealed class WebRequestReplay(IAppDbContext db, WebBranchScope scope, ISaveConflictDetector conflicts, IFileHasher hasher)
{
    public async Task<Result<WebRequestResult>> ExecuteAsync(WebStoreAccess access, string operation, string key,
        ReadOnlyMemory<byte> request, Func<Task<Result<WebRequestResult>>> execute, CancellationToken token, bool consistentReads = false)
    {
        if (!ReferenceEquals(scope.Access, access))
        {
            throw new InvalidOperationException("Replay requires the principal validated in this store scope.");
        }

        if (!Valid(operation, 60) || !Valid(key, 100))
        {
            return Result<WebRequestResult>.Failure(Error.Validation("مفتاح إعادة الطلب غير صالح.", "web_request_key_invalid"));
        }

        var digest = hasher.Hash(request.ToArray());
        Task<WebRequestKey?> FindAsync() => db.WebRequestKeys.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == access.BranchId && row.PrincipalKind == access.PrincipalKind &&
            row.PrincipalKey == access.PrincipalKey && row.Operation == operation && row.ClientKey == key, token);

        var previous = await FindAsync();
        if (previous is not null)
        {
            return Replay(previous, digest);
        }

        var reservation = new WebRequestKey
        {
            BranchId = access.BranchId, PrincipalKind = access.PrincipalKind, PrincipalKey = access.PrincipalKey,
            Operation = operation, ClientKey = key, RequestDigest = digest,
        };

        await using (var transaction = consistentReads
            ? await db.BeginConsistentReadAsync(token)
            : await db.Database.BeginTransactionAsync(token))
        {
            db.WebRequestKeys.Add(reservation);
            try
            {
                await db.SaveChangesAsync(token);
            }
            catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue)
            {
                await transaction.RollbackAsync(token);
                db.Entry(reservation).State = EntityState.Detached;
                previous = await FindAsync() ?? throw new InvalidOperationException("The winning request key is missing.", exception);
                return Replay(previous, digest);
            }

            var result = await execute();
            if (result.IsFailure)
            {
                return result;
            }

            if (result.Value.ResourceId <= 0 || result.Value.StatusCode is < 200 or > 299)
            {
                throw new InvalidOperationException("A completed operation needs a resource and a success status.");
            }

            reservation.ResourceId = result.Value.ResourceId;
            reservation.ResultCode = result.Value.StatusCode;
            await db.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
            return result;
        }
    }

    private static bool Valid(string value, int maxLength) =>
        value.Length > 0 && value.Length <= maxLength && value.All(character => character is > ' ' and <= '~');

    private static Result<WebRequestResult> Replay(WebRequestKey row, string digest)
    {
        if (!string.Equals(row.RequestDigest, digest, StringComparison.Ordinal))
        {
            return Result<WebRequestResult>.Failure(Error.Conflict("مفتاح الإعادة مستخدم لطلب مختلف.", "web_request_key_reused"));
        }

        return row.ResourceId is long id && row.ResultCode is int status
            ? Result<WebRequestResult>.Success(new(id, status))
            : throw new InvalidOperationException("The stored request result is missing.");
    }
}
