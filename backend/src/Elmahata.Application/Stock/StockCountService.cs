using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Starts and cancels counting sessions. Starting takes the stock rows of every variant in the
/// scope, so a movement that is running either ends before the snapshot is taken or finds the
/// variant frozen. It leaves the transaction to the caller, as the other stock services do.
/// </summary>
public sealed class StockCountService
{
    public const int MaxSelectedVariants = 500;
    public const int MaxNotesLength = 500;

    private readonly IAppDbContext _context;
    private readonly IStockRowLock _rowLock;
    private readonly IDocumentNumberService _numbers;
    private readonly IActivityLogger _activity;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly StockBranchResolver _branches;

    public StockCountService(
        IAppDbContext context,
        IStockRowLock rowLock,
        IDocumentNumberService numbers,
        IActivityLogger activity,
        IClock clock,
        ICurrentUser currentUser,
        StockBranchResolver branches)
    {
        _context = context;
        _rowLock = rowLock;
        _numbers = numbers;
        _activity = activity;
        _clock = clock;
        _currentUser = currentUser;
        _branches = branches;
    }

    public async Task<Result<StockCountListItem>> StartAsync(
        StartStockCountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureTransaction();

        if (_currentUser.UserId is not { } userId)
        {
            return Fail(StockCountErrors.NotSignedIn);
        }

        if (request.Location is not (StockLocation.Goods or StockLocation.Storage))
        {
            return Fail(StockErrors.InvalidLocation);
        }

        if (!Enum.IsDefined(request.Scope))
        {
            return Fail(StockCountErrors.InvalidScope);
        }

        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        if (notes is { Length: > MaxNotesLength })
        {
            return Fail(StockCountErrors.NotesTooLong);
        }

        var selected = request.VariantIds?.Distinct().ToList() ?? [];

        if (CheckScope(request, selected) is { } invalid)
        {
            return Fail(invalid);
        }

        var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Fail(branch.Error);
        }

        var branchId = branch.Value;

        if (await HasOpenCountAsync(branchId, request.Location, cancellationToken))
        {
            return Fail(StockCountErrors.AlreadyOpen);
        }

        var candidates = await FindVariantsAsync(request, selected, cancellationToken);

        if (candidates.IsFailure)
        {
            return Fail(candidates.Error);
        }

        // The number makes starters of the same branch wait for each other, so the second one
        // looks again at the open count only after the first has finished.
        var number = await _numbers.NextAsync(branchId, DocumentType.StockCount, cancellationToken);

        if (await HasOpenCountAsync(branchId, request.Location, cancellationToken))
        {
            return Fail(StockCountErrors.AlreadyOpen);
        }

        // Every candidate is locked, also those that end up outside the count, because whether
        // a variant without stock joins depends on a quantity that may still be changing.
        await _rowLock.LockAsync(
            candidates.Value.Select(variant => Target(variant.Id, branchId, request.Location)),
            cancellationToken);

        var quantities = await QuantitiesAsync(branchId, request.Location, cancellationToken);
        var count = new StockCount
        {
            BranchId = branchId,
            Location = request.Location,
            Number = number.Text,
            Scope = request.Scope,
            CategoryId = request.Scope == StockCountScope.Category ? request.CategoryId : null,
            Status = StockCountStatus.Counting,
            StartedAtUtc = _clock.UtcNow,
            StartedById = userId,
            Notes = notes,
        };

        foreach (var variant in candidates.Value)
        {
            var quantity = quantities.GetValueOrDefault(variant.Id);

            if (variant.Active || quantity != 0)
            {
                count.Lines.Add(new StockCountLine { VariantId = variant.Id, SystemQuantity = quantity });
            }
        }

        if (count.Lines.Count == 0)
        {
            return Fail(StockCountErrors.EmptyScope);
        }

        _context.StockCounts.Add(count);
        await _context.SaveChangesAsync(cancellationToken);

        _activity.Add(new ActivityEntry(
            ActivityActions.StockCountStarted,
            ActivityEntityTypes.StockCount,
            count.Id.ToString(CultureInfo.InvariantCulture))
        {
            NewValues = new StartedSnapshot(
                count.Number,
                count.BranchId,
                count.Location,
                count.Scope,
                count.CategoryId,
                count.Lines.Count),
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<StockCountListItem>.Success(StockCountReader.ToItem(count, count.Lines.Count));
    }

    public async Task<Result<StockCountListItem>> CancelAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        EnsureTransaction();

        // The branch filter hides the counts of other branches.
        var count = await _context.StockCounts.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (count is null)
        {
            return Fail(StockCountErrors.NotFound);
        }

        if (count.Status != StockCountStatus.Counting)
        {
            return Fail(StockCountErrors.NotOpen);
        }

        var variantIds = await _context.StockCountLines
            .IgnoreQueryFilters()
            .Where(line => line.StockCountId == id)
            .Select(line => line.VariantId)
            .ToListAsync(cancellationToken);

        // The same rows are taken by a movement and by posting, so they cannot overlap.
        await _rowLock.LockAsync(
            variantIds.Select(variantId => Target(variantId, count.BranchId, count.Location)),
            cancellationToken);

        var status = await _context.StockCounts
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(item => item.Id == id)
            .Select(item => item.Status)
            .SingleAsync(cancellationToken);

        if (status != StockCountStatus.Counting)
        {
            return Fail(StockCountErrors.NotOpen);
        }

        count.Status = StockCountStatus.Cancelled;
        await _context.SaveChangesAsync(cancellationToken);

        _activity.Add(new ActivityEntry(
            ActivityActions.StockCountCancelled,
            ActivityEntityTypes.StockCount,
            count.Id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = new StatusSnapshot(StockCountStatus.Counting),
            NewValues = new StatusSnapshot(StockCountStatus.Cancelled),
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<StockCountListItem>.Success(StockCountReader.ToItem(count, variantIds.Count));
    }

    private static Result<StockCountListItem> Fail(Error error) => Result<StockCountListItem>.Failure(error);

    internal static StockLockTarget Target(int variantId, int branchId, StockLocation location) =>
        location == StockLocation.Goods
            ? StockLockTarget.Goods(variantId, branchId)
            : StockLockTarget.Storage(variantId, branchId);

    private static Error? CheckScope(StartStockCountRequest request, List<int> selected)
    {
        switch (request.Scope)
        {
            case StockCountScope.Full:
                return request.CategoryId is not null || selected.Count > 0
                    ? StockCountErrors.ScopeMismatch
                    : null;
            case StockCountScope.Category:
                return request.CategoryId is null || selected.Count > 0
                    ? StockCountErrors.ScopeMismatch
                    : null;
            default:
                if (request.CategoryId is not null)
                {
                    return StockCountErrors.ScopeMismatch;
                }

                if (selected.Count is 0 or > MaxSelectedVariants)
                {
                    return StockCountErrors.TooManyVariants;
                }

                return selected.Any(id => id < 1) ? StockCountErrors.InvalidScope : null;
        }
    }

    private Task<bool> HasOpenCountAsync(int branchId, StockLocation location, CancellationToken cancellationToken) =>
        _context.StockCounts
            .IgnoreQueryFilters()
            .AnyAsync(
                count => count.BranchId == branchId
                    && count.Location == location
                    && count.Status == StockCountStatus.Counting,
                cancellationToken);

    // Active variants of active products, or the variants that were named. A variant that is
    // not active joins later only when it still has stock.
    private async Task<Result<List<Candidate>>> FindVariantsAsync(
        StartStockCountRequest request,
        List<int> selected,
        CancellationToken cancellationToken)
    {
        if (request.Scope == StockCountScope.Selected)
        {
            var found = await _context.ProductVariants
                .Where(variant => selected.Contains(variant.Id))
                .Select(variant => variant.Id)
                .ToListAsync(cancellationToken);

            return found.Count != selected.Count
                ? Result<List<Candidate>>.Failure(StockErrors.VariantNotFound)
                : Result<List<Candidate>>.Success(found.Select(id => new Candidate(id, true)).ToList());
        }

        var variants = _context.ProductVariants.AsQueryable();

        if (request.Scope == StockCountScope.Category)
        {
            var path = await _context.Categories
                .Where(category => category.Id == request.CategoryId)
                .Select(category => category.Path)
                .FirstOrDefaultAsync(cancellationToken);

            if (path is null)
            {
                return Result<List<Candidate>>.Failure(StockCountErrors.CategoryNotFound);
            }

            variants = variants.Where(variant =>
                variant.Product.Category != null && variant.Product.Category.Path.StartsWith(path));
        }

        var rows = await variants
            .Select(variant => new { variant.Id, Active = variant.IsActive && variant.Product.IsActive })
            .ToListAsync(cancellationToken);

        return Result<List<Candidate>>.Success(rows.Select(row => new Candidate(row.Id, row.Active)).ToList());
    }

    private async Task<Dictionary<int, int>> QuantitiesAsync(
        int branchId,
        StockLocation location,
        CancellationToken cancellationToken) =>
        location == StockLocation.Goods
            ? await _context.StockLevels
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(level => level.BranchId == branchId)
                .ToDictionaryAsync(level => level.VariantId, level => level.Quantity, cancellationToken)
            : await _context.StorageLevels
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(level => level.BranchId == branchId)
                .ToDictionaryAsync(level => level.VariantId, level => level.Quantity, cancellationToken);

    private void EnsureTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A stock count must start or end inside a transaction.");
        }
    }

    private readonly record struct Candidate(int Id, bool Active);

    private sealed record StartedSnapshot(
        string Number,
        int BranchId,
        StockLocation Location,
        StockCountScope Scope,
        int? CategoryId,
        int LineCount);

    private sealed record StatusSnapshot(StockCountStatus Status);
}
