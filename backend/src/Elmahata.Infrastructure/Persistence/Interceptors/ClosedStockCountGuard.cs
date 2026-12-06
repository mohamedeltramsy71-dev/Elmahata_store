using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Stock counts are never deleted. A posted or cancelled count, its lines and their scanned
/// pieces are never changed. When the count of a line is not loaded, the database is asked.
/// </summary>
public sealed class ClosedStockCountGuard : SaveChangesInterceptor
{
    private const string ClosedMessage = "A posted or cancelled stock count cannot be changed.";

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (eventData.Context is { } context)
        {
            var (countIds, lineIds) = Inspect(context);

            Refuse(countIds.Count > 0 && ClosedCounts(context, countIds).Any());
            Refuse(lineIds.Count > 0 && ClosedLines(context, lineIds).Any());
        }

        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (eventData.Context is { } context)
        {
            var (countIds, lineIds) = Inspect(context);

            Refuse(countIds.Count > 0
                && await ClosedCounts(context, countIds).AnyAsync(cancellationToken));
            Refuse(lineIds.Count > 0
                && await ClosedLines(context, lineIds).AnyAsync(cancellationToken));
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Refuse(bool closed)
    {
        if (closed)
        {
            throw new InvalidOperationException(ClosedMessage);
        }
    }

    private static IQueryable<StockCount> ClosedCounts(DbContext context, List<int> ids) =>
        context.Set<StockCount>()
            .IgnoreQueryFilters()
            .Where(count => ids.Contains(count.Id) && count.Status != StockCountStatus.Counting);

    private static IQueryable<StockCountLine> ClosedLines(DbContext context, List<long> ids) =>
        context.Set<StockCountLine>()
            .IgnoreQueryFilters()
            .Where(line => ids.Contains(line.Id)
                && line.StockCount.Status != StockCountStatus.Counting);

    // Checks everything that is loaded, and returns what only the database can answer.
    private static (List<int> CountIds, List<long> LineIds) Inspect(DbContext context)
    {
        var counts = context.ChangeTracker.Entries<StockCount>().ToList();
        var lines = context.ChangeTracker.Entries<StockCountLine>().ToList();

        foreach (var count in counts)
        {
            if (count.State == EntityState.Deleted)
            {
                throw new InvalidOperationException("Stock counts cannot be deleted.");
            }

            Refuse(count.State == EntityState.Modified && IsClosed(count));
        }

        var countIds = new HashSet<int>();
        var lineIds = new HashSet<long>();

        foreach (var line in lines.Where(IsChanged))
        {
            foreach (var id in Keys(line.Property(item => item.StockCountId)))
            {
                CheckCount(counts, id, countIds);
            }
        }

        foreach (var scan in context.ChangeTracker.Entries<StockCountUnit>().Where(IsChanged))
        {
            foreach (var lineId in Keys(scan.Property(item => item.StockCountLineId)))
            {
                var line = lines.Find(item => item.Property(entity => entity.Id).CurrentValue == lineId);

                if (line is null)
                {
                    lineIds.Add(lineId);
                    continue;
                }

                CheckCount(counts, line.Property(item => item.StockCountId).CurrentValue, countIds);
            }
        }

        return (countIds.ToList(), lineIds.ToList());
    }

    private static void CheckCount(
        List<EntityEntry<StockCount>> counts,
        int id,
        HashSet<int> unknownIds)
    {
        var count = counts.Find(item => item.Property(entity => entity.Id).CurrentValue == id);

        if (count is null)
        {
            unknownIds.Add(id);
            return;
        }

        Refuse(count.State != EntityState.Added && IsClosed(count));
    }

    // The original status allows the save that posts or cancels an open count.
    private static bool IsClosed(EntityEntry<StockCount> count) =>
        count.Property(item => item.Status).OriginalValue != StockCountStatus.Counting;

    private static bool IsChanged(EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    // Where a row was and where it goes: both counts must be open.
    private static IEnumerable<TKey> Keys<TEntity, TKey>(PropertyEntry<TEntity, TKey> key)
        where TEntity : class
        where TKey : struct
    {
        var state = key.EntityEntry.State;

        if (state != EntityState.Added)
        {
            yield return key.OriginalValue;
        }

        if (state != EntityState.Deleted)
        {
            yield return key.CurrentValue;
        }
    }
}
