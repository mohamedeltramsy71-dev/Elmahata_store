using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Saves what was counted in an open session. A variant that is entered again replaces its
/// earlier entry. The rows of the variants are taken first, as posting and a movement take
/// them, so an entry and a posting cannot overlap.
/// </summary>
public sealed class StockCountEntryService
{
    public const int MaxLines = 500;
    public const int MaxQuantity = 1_000_000;
    public const int MaxReasonLength = 300;

    private readonly IAppDbContext _context;
    private readonly IStockRowLock _rowLock;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public StockCountEntryService(
        IAppDbContext context,
        IStockRowLock rowLock,
        IClock clock,
        ICurrentUser currentUser)
    {
        _context = context;
        _rowLock = rowLock;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<Result<StockCountLinesResult>> SaveAsync(
        int countId,
        CountLinesRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureTransaction();

        if (_currentUser.UserId is not { } userId)
        {
            return Fail(StockCountErrors.NotSignedIn);
        }

        var entries = request.Lines ?? [];

        if (CheckEntries(entries) is { } invalid)
        {
            return Fail(invalid);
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

        var variantIds = entries.Select(entry => entry.VariantId).ToList();

        await _rowLock.LockAsync(
            variantIds.Select(variantId => StockCountService.Target(variantId, count.BranchId, count.Location)),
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

        var lines = await _context.StockCountLines
            .IgnoreQueryFilters()
            .Where(line => line.StockCountId == countId && variantIds.Contains(line.VariantId))
            .ToListAsync(cancellationToken);

        if (lines.Count != variantIds.Count)
        {
            return Fail(StockCountErrors.LineNotInCount);
        }

        var tracked = await _context.ProductVariants
            .IgnoreQueryFilters()
            .Where(variant => variantIds.Contains(variant.Id))
            .Select(variant => new { variant.Id, variant.Product.IsSerialTracked })
            .ToDictionaryAsync(variant => variant.Id, variant => variant.IsSerialTracked, cancellationToken);
        var scans = new Dictionary<int, List<ProductUnit>>();

        foreach (var entry in entries)
        {
            if (tracked[entry.VariantId])
            {
                var scanned = entry.Serials?.Select(SerialNumber.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).Count();

                if (scanned is null || (entry.CountedQuantity is not null && entry.CountedQuantity != scanned))
                {
                    return Fail(StockCountErrors.TrackedNeedsSerials);
                }
            }
            else if (entry.Serials is { Count: > 0 })
            {
                return Fail(StockCountErrors.SerialsNotAllowed);
            }
            else if (entry.CountedQuantity is null)
            {
                return Fail(StockCountErrors.QuantityRequired);
            }
        }

        var trackedEntries = entries.Where(entry => tracked[entry.VariantId]).ToList();
        var resolved = await ResolveSerialsAsync(count, trackedEntries, cancellationToken);

        if (resolved.IsFailure)
        {
            return Fail(resolved.Error);
        }

        foreach (var pair in resolved.Value)
        {
            scans[pair.Key] = pair.Value;
        }

        var now = _clock.UtcNow;
        var lineIds = lines.Select(line => line.Id).ToList();
        var existing = await _context.StockCountUnits
            .Where(scan => lineIds.Contains(scan.StockCountLineId))
            .ToListAsync(cancellationToken);

        foreach (var entry in entries)
        {
            var line = lines.Single(item => item.VariantId == entry.VariantId);

            if (scans.TryGetValue(entry.VariantId, out var units))
            {
                var wanted = units.Select(unit => unit.Id).ToHashSet();
                var current = existing.Where(scan => scan.StockCountLineId == line.Id).ToList();

                foreach (var scan in current.Where(scan => !wanted.Contains(scan.ProductUnitId)))
                {
                    _context.StockCountUnits.Remove(scan);
                }

                var kept = current.Select(scan => scan.ProductUnitId).ToHashSet();

                foreach (var unit in units.Where(unit => !kept.Contains(unit.Id)))
                {
                    _context.StockCountUnits.Add(new StockCountUnit
                    {
                        StockCountLineId = line.Id,
                        ProductUnitId = unit.Id,
                        ScannedAtUtc = now,
                    });
                }

                line.CountedQuantity = units.Count;
            }
            else
            {
                line.CountedQuantity = entry.CountedQuantity;
            }

            line.Reason = string.IsNullOrWhiteSpace(entry.Reason) ? null : entry.Reason.Trim();
            line.CountedAtUtc = now;
            line.CountedById = userId;
        }

        await _context.SaveChangesAsync(cancellationToken);

        var total = await _context.StockCountLines
            .IgnoreQueryFilters()
            .CountAsync(line => line.StockCountId == countId, cancellationToken);
        var counted = await _context.StockCountLines
            .IgnoreQueryFilters()
            .CountAsync(line => line.StockCountId == countId && line.CountedQuantity != null, cancellationToken);
        var items = await StockCountReader.Project(_context.StockCountLines
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(line => line.StockCountId == countId && variantIds.Contains(line.VariantId))
                .OrderBy(line => line.Variant.DisplayName)
                .ThenBy(line => line.Id))
            .ToListAsync(cancellationToken);

        return Result<StockCountLinesResult>.Success(new StockCountLinesResult(counted, total, items));
    }

    private static Result<StockCountLinesResult> Fail(Error error) => Result<StockCountLinesResult>.Failure(error);

    private static Error? CheckEntries(IReadOnlyList<CountLineEntry> entries)
    {
        if (entries.Count is 0 or > MaxLines)
        {
            return StockCountErrors.TooManyLines;
        }

        if (entries.Select(entry => entry.VariantId).Distinct().Count() != entries.Count)
        {
            return StockCountErrors.DuplicateLine;
        }

        foreach (var entry in entries)
        {
            if (entry.VariantId < 1
                || entry.CountedQuantity is < 0 or > MaxQuantity
                || entry.Reason is { Length: > MaxReasonLength }
                || entry.Serials?.Any(string.IsNullOrWhiteSpace) == true)
            {
                return StockCountErrors.InvalidLine;
            }
        }

        return null;
    }

    // Each scanned number must be a piece of the variant that is in stock in the counted place.
    private async Task<Result<Dictionary<int, List<ProductUnit>>>> ResolveSerialsAsync(
        StockCount count,
        List<CountLineEntry> entries,
        CancellationToken cancellationToken)
    {
        var scans = new Dictionary<int, List<ProductUnit>>();

        if (entries.Count == 0)
        {
            return Result<Dictionary<int, List<ProductUnit>>>.Success(scans);
        }

        var serials = entries
            .SelectMany(entry => entry.Serials!)
            .Select(SerialNumber.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var units = await _context.ProductUnits
            .IgnoreQueryFilters()
            .Where(unit => unit.BranchId == count.BranchId
                && (serials.Contains(unit.Serial1) || (unit.Serial2 != null && serials.Contains(unit.Serial2))))
            .ToListAsync(cancellationToken);

        foreach (var entry in entries)
        {
            var found = new List<ProductUnit>();

            foreach (var serial in entry.Serials!.Select(SerialNumber.Normalize).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var unit = units.FirstOrDefault(item =>
                    string.Equals(item.Serial1, serial, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Serial2, serial, StringComparison.OrdinalIgnoreCase));

                if (unit is null)
                {
                    return Result<Dictionary<int, List<ProductUnit>>>.Failure(StockCountErrors.SerialNotFound(serial));
                }

                if (unit.VariantId != entry.VariantId
                    || unit.Location != count.Location
                    || unit.Status != ProductUnitStatus.InStock)
                {
                    return Result<Dictionary<int, List<ProductUnit>>>.Failure(StockCountErrors.SerialNotInCount(serial));
                }

                if (!found.Contains(unit))
                {
                    found.Add(unit);
                }
            }

            scans[entry.VariantId] = found;
        }

        return Result<Dictionary<int, List<ProductUnit>>>.Success(scans);
    }

    private void EnsureTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Count entries must be saved inside a transaction.");
        }
    }
}
