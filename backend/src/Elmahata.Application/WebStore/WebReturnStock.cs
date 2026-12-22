using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Sales;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

internal sealed record WebStockReturnLine(WebFulfillmentLine Original, int Quantity, SaleReturnDisposition Disposition,
    long[] ProductUnitIds, string? Notes);

public sealed class WebReturnStock(IAppDbContext db, ISerialLock serials, IStockRowLock stockLocks, IStockService stock)
{
    private static readonly Error Unavailable = Error.Conflict("البضاعة المرتجعة لا تطابق البضاعة المنفذة.", "web_return_stock_unavailable");

    internal async Task LockAsync(WebFulfillment source, CancellationToken token)
    {
        var unitIds = source.Lines.SelectMany(row => row.Units).Select(row => row.ProductUnitId).ToArray();
        var keys = await db.ProductUnits.AsNoTracking().Where(row => row.BranchId == source.BranchId && unitIds.Contains(row.Id))
            .Select(row => new { row.Serial1, row.Serial2 }).ToArrayAsync(token);
        await serials.LockAsync(keys.SelectMany(row => row.Serial2 is null ? [row.Serial1] : new[] { row.Serial1, row.Serial2 }), token);
        await stockLocks.LockAsync(source.Lines.Select(row => row.VariantId).Distinct().SelectMany(variant => new[]
        {
            StockLockTarget.Goods(variant, source.BranchId), StockLockTarget.Storage(variant, source.BranchId),
            StockLockTarget.BranchCost(variant, source.BranchId), StockLockTarget.Damaged(variant, source.BranchId),
            StockLockTarget.CompanyCost(variant),
        }), token);
    }

    internal async Task<Result> RestoreAsync(WebFulfillment source, IReadOnlyList<WebStockReturnLine> inspected,
        string reason, CancellationToken token)
    {
        var unitIds = inspected.SelectMany(row => row.ProductUnitIds).ToArray();
        var units = await db.ProductUnits.IgnoreQueryFilters().Where(row => row.BranchId == source.BranchId && unitIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, token);
        var seen = new HashSet<long>();
        var movements = new List<(StockLocation Location, StockLine Line, string? Notes)>();
        foreach (var line in inspected)
        {
            var original = line.Original;
            bool damaged = line.Disposition == SaleReturnDisposition.Damaged;
            var location = damaged ? StockLocation.Damaged : StockLocation.Goods;
            if (line.Quantity <= 0 || !Enum.IsDefined(line.Disposition) ||
                line.ProductUnitIds.Length != (original.SerialTracked ? line.Quantity : 0))
                return Result.Failure(Unavailable);

            if (!original.SerialTracked)
            {
                movements.Add((location, new StockLine(original.VariantId, line.Quantity,
                    original.CostUnknown ? null : original.TotalCost / original.Quantity)
                {
                    SourceLineId = original.PriceLineId, CostUnknown = original.CostUnknown,
                }, line.Notes));
                continue;
            }

            foreach (long unitId in line.ProductUnitIds)
            {
                var snapshot = original.Units.SingleOrDefault(row => row.ProductUnitId == unitId);
                if (snapshot is null || !seen.Add(unitId) || !units.TryGetValue(unitId, out var unit) ||
                    unit.VariantId != original.VariantId || unit.Status != ProductUnitStatus.Sold ||
                    unit.Location != StockLocation.Goods || unit.SaleLineId is not null || unit.SoldAtUtc != source.ExecutedAtUtc ||
                    unit.Serial1 != snapshot.Serial1Snapshot || unit.Serial2 != snapshot.Serial2Snapshot)
                    return Result.Failure(Unavailable);

                movements.Add((location, new StockLine(original.VariantId, 1, snapshot.ActualCost)
                {
                    SourceLineId = original.PriceLineId, Unit = unit,
                }, line.Notes));
            }
        }

        foreach (var group in movements.GroupBy(row => row.Location).OrderBy(group => group.Key))
        {
            var result = await stock.MoveAsync(new StockMoveRequest(source.BranchId, StockMovementType.SaleReturnIn,
                group.Key, group.Select(row => row.Line).ToArray())
            {
                SourceType = DocumentType.WebOrder, SourceId = source.OrderId, Reason = reason,
            }, token);
            if (result.IsFailure) return Result.Failure(result.Error);
            foreach (var row in group)
            {
                if (row.Line.Unit is not { } unit) continue;
                unit.Location = group.Key;
                unit.Status = group.Key == StockLocation.Damaged ? ProductUnitStatus.Defective : ProductUnitStatus.InStock;
                unit.UnitCost = row.Line.UnitCost!.Value;
                unit.ConditionNotes = row.Notes ?? unit.ConditionNotes;
                unit.SoldAtUtc = null;
                unit.WarrantyEndsAtUtc = null;
            }
            await db.SaveChangesAsync(token);
        }
        return Result.Success();
    }
}
