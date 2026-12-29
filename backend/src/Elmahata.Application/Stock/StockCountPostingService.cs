using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Posts a counted session: every difference becomes a stocktake movement with the reason of
/// its line, and the freeze ends. A piece that was in stock and was not scanned is written off.
/// Everything is saved with the caller's transaction, or none of it.
/// </summary>
public sealed class StockCountPostingService
{
    private readonly IAppDbContext _context;
    private readonly IStockRowLock _rowLock;
    private readonly IStockService _stock;
    private readonly IActivityLogger _activity;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public StockCountPostingService(
        IAppDbContext context,
        IStockRowLock rowLock,
        IStockService stock,
        IActivityLogger activity,
        IClock clock,
        ICurrentUser currentUser)
    {
        _context = context;
        _rowLock = rowLock;
        _stock = stock;
        _activity = activity;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<Result<StockCountPostResult>> PostAsync(
        int countId,
        CancellationToken cancellationToken = default)
    {
        EnsureTransaction();

        if (_currentUser.UserId is not { } userId)
        {
            return Fail(StockCountErrors.NotSignedIn);
        }

        // The branch filter hides the counts of other branches.
        var count = await _context.StockCounts.FirstOrDefaultAsync(item => item.Id == countId, cancellationToken);

        if (count is null)
        {
            return Fail(StockCountErrors.NotFound);
        }

        if (count.Status != StockCountStatus.Counting)
        {
            return Fail(StockCountErrors.NotOpen);
        }

        var lines = await _context.StockCountLines
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(line => line.StockCountId == countId)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        await _rowLock.LockAsync(
            lines.Select(line => StockCountService.Target(line.VariantId, count.BranchId, count.Location)),
            cancellationToken);

        var status = await _context.StockCounts
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(item => item.Id == countId)
            .Select(item => item.Status)
            .SingleAsync(cancellationToken);

        if (status != StockCountStatus.Counting)
        {
            return Fail(StockCountErrors.NotOpen);
        }

        // Entries may have been saved while the rows were being waited for.
        lines = await _context.StockCountLines
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(line => line.StockCountId == countId)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var remaining = lines.Count(line => line.CountedQuantity is null);

        if (remaining > 0)
        {
            return Fail(StockCountErrors.Incomplete(remaining));
        }

        var levels = await LevelsAsync(count, cancellationToken);

        if (lines.Any(line => levels.GetValueOrDefault(line.VariantId).Quantity != line.SystemQuantity))
        {
            return Fail(StockCountErrors.StockChanged);
        }

        if (count.Location == StockLocation.Goods
            && lines.Any(line => line.CountedQuantity < levels.GetValueOrDefault(line.VariantId).Reserved))
        {
            return Fail(StockCountErrors.BelowReserved);
        }

        var differences = lines.Where(line => line.CountedQuantity != line.SystemQuantity).ToList();
        var withoutReason = differences.Count(line => string.IsNullOrWhiteSpace(line.Reason));

        if (withoutReason > 0)
        {
            return Fail(StockCountErrors.ReasonRequired(withoutReason));
        }

        var variantIds = differences.Select(line => line.VariantId).ToList();
        var trackedIds = await _context.ProductVariants
            .IgnoreQueryFilters()
            .Where(variant => variantIds.Contains(variant.Id) && variant.Product.IsSerialTracked)
            .Select(variant => variant.Id)
            .ToListAsync(cancellationToken);
        var missing = await MissingUnitsAsync(count, differences, trackedIds, cancellationToken);

        if (missing.IsFailure)
        {
            return Fail(missing.Error);
        }

        var movements = 0;
        var written = 0;
        var quantityIn = 0;
        var quantityOut = 0;

        foreach (var line in differences)
        {
            var difference = line.CountedQuantity!.Value - line.SystemQuantity;
            var reason = line.Reason!.Trim();

            if (trackedIds.Contains(line.VariantId))
            {
                var units = missing.Value[line.Id];
                var stockLines = units.Select(unit => new StockLine(line.VariantId, 1) { Unit = unit }).ToArray();
                var moved = await MoveAsync(count, line, StockMovementType.StocktakeOut, stockLines, reason, cancellationToken);
                if (moved.IsFailure)
                {
                    return Fail(moved.Error);
                }

                foreach (var unit in units)
                {
                    unit.Status = ProductUnitStatus.WrittenOff;
                }

                movements += units.Count;
                written += units.Count;
                quantityOut += units.Count;

                continue;
            }

            var type = difference > 0 ? StockMovementType.StocktakeIn : StockMovementType.StocktakeOut;
            var result = await MoveAsync(count, line, type, [new StockLine(line.VariantId, Math.Abs(difference))], reason, cancellationToken);

            if (result.IsFailure)
            {
                return Fail(result.Error);
            }

            movements++;

            if (difference > 0)
            {
                quantityIn += difference;
            }
            else
            {
                quantityOut -= difference;
            }
        }

        count.Status = StockCountStatus.Posted;
        count.PostedAtUtc = _clock.UtcNow;
        count.PostedById = userId;
        await _context.SaveChangesAsync(cancellationToken);

        _activity.Add(new ActivityEntry(
            ActivityActions.StockCountPosted,
            ActivityEntityTypes.StockCount,
            count.Id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = new StatusSnapshot(StockCountStatus.Counting),
            NewValues = new PostedSnapshot(
                count.Number,
                StockCountStatus.Posted,
                lines.Count,
                differences.Count,
                quantityIn,
                quantityOut,
                written),
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<StockCountPostResult>.Success(new StockCountPostResult(
            StockCountReader.ToItem(count, lines.Count),
            differences.Count,
            movements,
            written));
    }

    private static Result<StockCountPostResult> Fail(Error error) => Result<StockCountPostResult>.Failure(error);

    private Task<Result<IReadOnlyList<StockMovementResult>>> MoveAsync(
        StockCount count,
        StockCountLine line,
        StockMovementType type,
        IReadOnlyList<StockLine> stockLines,
        string reason,
        CancellationToken cancellationToken) =>
        _stock.MoveAsync(
            new StockMoveRequest(count.BranchId, type, count.Location, stockLines)
            {
                SourceType = DocumentType.StockCount,
                SourceId = count.Id,
                SourceLineId = line.Id,
                Reason = reason,
            },
            cancellationToken);

    // The pieces in stock that were not scanned. Their number must be the shortfall of the line.
    private async Task<Result<Dictionary<long, List<ProductUnit>>>> MissingUnitsAsync(
        StockCount count,
        List<StockCountLine> differences,
        List<int> trackedIds,
        CancellationToken cancellationToken)
    {
        var missing = new Dictionary<long, List<ProductUnit>>();
        var tracked = differences.Where(line => trackedIds.Contains(line.VariantId)).ToList();

        if (tracked.Count == 0)
        {
            return Result<Dictionary<long, List<ProductUnit>>>.Success(missing);
        }

        var variantIds = tracked.Select(line => line.VariantId).ToList();
        var lineIds = tracked.Select(line => line.Id).ToList();
        var inStock = await _context.ProductUnits
            .IgnoreQueryFilters()
            .Where(unit => unit.BranchId == count.BranchId
                && unit.Location == count.Location
                && unit.Status == ProductUnitStatus.InStock
                && variantIds.Contains(unit.VariantId))
            .ToListAsync(cancellationToken);
        var scanned = await _context.StockCountUnits
            .AsNoTracking()
            .Where(scan => lineIds.Contains(scan.StockCountLineId))
            .Select(scan => new { scan.StockCountLineId, scan.ProductUnitId })
            .ToListAsync(cancellationToken);

        foreach (var line in tracked)
        {
            var seen = scanned.Where(scan => scan.StockCountLineId == line.Id).Select(scan => scan.ProductUnitId).ToHashSet();
            var notSeen = inStock
                .Where(unit => unit.VariantId == line.VariantId && !seen.Contains(unit.Id))
                .OrderBy(unit => unit.Id)
                .ToList();

            // Only a shortfall can come from pieces, and it must match the pieces that are left.
            if (line.CountedQuantity >= line.SystemQuantity
                || notSeen.Count != line.SystemQuantity - line.CountedQuantity)
            {
                return Result<Dictionary<long, List<ProductUnit>>>.Failure(StockCountErrors.StockChanged);
            }

            missing[line.Id] = notSeen;
        }

        return Result<Dictionary<long, List<ProductUnit>>>.Success(missing);
    }

    private async Task<Dictionary<int, (int Quantity, int Reserved)>> LevelsAsync(
        StockCount count,
        CancellationToken cancellationToken) =>
        count.Location == StockLocation.Goods
            ? await _context.StockLevels
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(level => level.BranchId == count.BranchId)
                .ToDictionaryAsync(level => level.VariantId, level => (level.Quantity, level.ReservedQuantity), cancellationToken)
            : await _context.StorageLevels
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(level => level.BranchId == count.BranchId)
                .ToDictionaryAsync(level => level.VariantId, level => (level.Quantity, 0), cancellationToken);

    private void EnsureTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A stock count must be posted inside a transaction.");
        }
    }

    private sealed record StatusSnapshot(StockCountStatus Status);

    private sealed record PostedSnapshot(
        string Number,
        StockCountStatus Status,
        int Lines,
        int LinesWithDifference,
        int QuantityIn,
        int QuantityOut,
        int UnitsWrittenOff);
}
