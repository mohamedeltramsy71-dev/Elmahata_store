using Elmahata.Application.Abstractions;
using Elmahata.Domain.Idempotency;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Idempotency;

/// <summary>
/// Runs an operation once for every key of a user. The key and the changes of the operation
/// are saved in one transaction, so there is never one without the other. An operation that
/// runs here must therefore not begin a transaction of its own.
/// </summary>
public sealed class IdempotencyService
{
    /// <summary>How long a repeated request is recognized.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private const int CleanupBatchSize = 500;

    private readonly IAppDbContext _context;
    private readonly IClock _clock;
    private readonly ISaveConflictDetector _conflicts;

    public IdempotencyService(IAppDbContext context, IClock clock, ISaveConflictDetector conflicts)
    {
        _context = context;
        _clock = clock;
        _conflicts = conflicts;
    }

    /// <param name="request">The request and its key.</param>
    /// <param name="operation">
    /// Returns its answer when it succeeds. It returns null when it fails, and then nothing
    /// it saved is kept and the key stays free.
    /// </param>
    /// <param name="cancellationToken">Stops the work before the operation has succeeded.</param>
    public async Task<IdempotencyOutcome> ExecuteAsync(
        IdempotentRequest request,
        Func<Task<StoredResponse?>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(operation);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var now = _clock.UtcNow;
        var existing = await FindAsync(request, cancellationToken);

        if (existing is not null)
        {
            if (existing.ExpiresAtUtc > now)
            {
                return Answer(existing, request);
            }

            _context.IdempotencyKeys.Remove(existing);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var reservation = Reserve(request, now);
        _context.IdempotencyKeys.Add(reservation);

        try
        {
            // A second request with the same key waits here until the first one has ended.
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (_conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            await transaction.RollbackAsync(cancellationToken);
            _context.IdempotencyKeys.Remove(reservation);
            var first = await FindAsync(request, cancellationToken)
                ?? throw new InvalidOperationException("The saved idempotency key was not found.", exception);

            return Answer(first, request);
        }

        var response = await operation();

        // Leaving without a commit undoes the reservation and whatever the operation saved.
        if (response is null)
        {
            return new IdempotencyOutcome(IdempotencyDecision.Executed);
        }

        reservation.StatusCode = response.StatusCode;
        reservation.ResponseBody = response.Body;

        // The operation has succeeded, so a client that stops waiting no longer undoes it.
        await _context.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);

        return new IdempotencyOutcome(IdempotencyDecision.Executed);
    }

    /// <summary>Removes the keys that are no longer recognized, and returns their number.</summary>
    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var deleted = 0;
        List<IdempotencyKey> batch;

        do
        {
            batch = await _context.IdempotencyKeys
                .Where(item => item.ExpiresAtUtc <= now)
                .OrderBy(item => item.Id)
                .Take(CleanupBatchSize)
                .ToListAsync(cancellationToken);

            _context.IdempotencyKeys.RemoveRange(batch);
            await _context.SaveChangesAsync(cancellationToken);
            deleted += batch.Count;
        }
        while (batch.Count == CleanupBatchSize);

        return deleted;
    }

    private Task<IdempotencyKey?> FindAsync(IdempotentRequest request, CancellationToken cancellationToken) =>
        _context.IdempotencyKeys.SingleOrDefaultAsync(
            item => item.UserId == request.UserId && item.Key == request.Key,
            cancellationToken);

    private static IdempotencyKey Reserve(IdempotentRequest request, DateTime now) => new()
    {
        UserId = request.UserId,
        Key = request.Key,
        Method = request.Method,
        Path = request.Path,
        RequestHash = request.RequestHash,
        CreatedAtUtc = now,
        ExpiresAtUtc = now + Retention,
    };

    private static IdempotencyOutcome Answer(IdempotencyKey saved, IdempotentRequest request)
    {
        var isSameRequest = string.Equals(saved.Method, request.Method, StringComparison.OrdinalIgnoreCase)
            && string.Equals(saved.Path, request.Path, StringComparison.OrdinalIgnoreCase)
            && string.Equals(saved.RequestHash, request.RequestHash, StringComparison.Ordinal);

        if (!isSameRequest)
        {
            return new IdempotencyOutcome(IdempotencyDecision.KeyReused);
        }

        var status = saved.StatusCode
            ?? throw new InvalidOperationException("The saved idempotency key has no response.");

        return new IdempotencyOutcome(
            IdempotencyDecision.Replayed,
            new StoredResponse(status, saved.ResponseBody));
    }
}
