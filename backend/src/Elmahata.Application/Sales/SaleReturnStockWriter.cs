using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public sealed class SaleReturnStockWriter
{
    private readonly IAppDbContext _context;
    private readonly IStockService _stock;

    public SaleReturnStockWriter(IAppDbContext context, IStockService stock)
    {
        _context = context;
        _stock = stock;
    }

    internal async Task<Result> RestoreAsync(
        int branchId, long shiftId, DocumentType sourceType, long sourceId,
        IReadOnlyList<PreparedReturnLine> lines, string reason, CancellationToken cancellationToken)
    {
        foreach (var group in lines.GroupBy(line => line.Entity.Disposition).OrderBy(group => group.Key))
        {
            bool damaged = group.Key == SaleReturnDisposition.Damaged;
            var location = damaged ? StockLocation.Damaged : StockLocation.Goods;
            var moves = group.SelectMany(line => ToStockLines(line, sourceType)).ToArray();
            var result = await _stock.MoveAsync(
                new StockMoveRequest(branchId, StockMovementType.SaleReturnIn, location, moves)
                {
                    SourceType = sourceType,
                    SourceId = sourceId,
                    ShiftId = shiftId,
                    Reason = reason,
                }, cancellationToken);
            if (result.IsFailure)
            {
                return Result.Failure(result.Error);
            }

            foreach (var line in group)
            {
                foreach (var piece in line.Units)
                {
                    piece.Unit.Status = damaged ? ProductUnitStatus.Defective : ProductUnitStatus.InStock;
                    piece.Unit.Location = location;
                    piece.Unit.Condition = piece.History.ConditionSnapshot;
                    piece.Unit.UnitCost = piece.History.UnitCost;
                    piece.Unit.ConditionNotes = line.Entity.ConditionNotes ?? piece.Unit.ConditionNotes;
                    piece.Unit.SaleLineId = null;
                    piece.Unit.SoldAtUtc = null;
                    piece.Unit.WarrantyEndsAtUtc = null;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    private static IEnumerable<StockLine> ToStockLines(PreparedReturnLine line, DocumentType source)
    {
        int variant = line.Original.VariantId;
        long sourceLine = source == DocumentType.SaleInvoice ? line.Original.Id : line.Entity.Id;
        if (line.Units.Count > 0)
        {
            foreach (var piece in line.Units)
            {
                yield return new StockLine(variant, 1, piece.History.UnitCost)
                {
                    SourceLineId = sourceLine,
                    Unit = piece.Unit,
                };
            }

            yield break;
        }

        int quantity = line.Entity.Quantity;
        if (line.Entity.CostUnknown)
        {
            yield return new StockLine(variant, quantity) { SourceLineId = sourceLine, CostUnknown = true };
            yield break;
        }

        // Split by one ten-thousandth when needed so the movements add up to the exact historic cost.
        const decimal scale = 10_000m;
        decimal units = line.Entity.ReversedCost * scale;
        decimal baseUnits = decimal.Truncate(units / quantity);
        int extra = (int)(units - baseUnits * quantity);
        if (quantity > extra)
        {
            yield return new StockLine(variant, quantity - extra, baseUnits / scale) { SourceLineId = sourceLine };
        }

        if (extra > 0)
        {
            yield return new StockLine(variant, extra, (baseUnits + 1m) / scale) { SourceLineId = sourceLine };
        }
    }
}
