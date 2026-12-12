using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;

namespace Elmahata.Application.Stock;

/// <summary>One variant and the quantity to move. The quantity is always more than zero.</summary>
/// <param name="UnitCost">
/// Required when stock comes in by a purchase or an opening balance. Anywhere else it is
/// only recorded, and the average of the branch is used when it is not given.
/// </param>
public sealed record StockLine(int VariantId, int Quantity, decimal? UnitCost = null)
{
    /// <summary>
    /// The piece this line is about. A variant that is followed by serial numbers moves only
    /// with its pieces, one piece to a line.
    /// </summary>
    public ProductUnit? Unit { get; init; }

    /// <summary>Overrides the document line for a movement within a batch.</summary>
    public long? SourceLineId { get; init; }

    public bool CostUnknown { get; init; }
}

/// <summary>Stock going in or out of one location of a branch.</summary>
public sealed record StockMoveRequest(
    int BranchId,
    StockMovementType Type,
    StockLocation Location,
    IReadOnlyList<StockLine> Lines)
{
    public DocumentType? SourceType { get; init; }

    public long? SourceId { get; init; }

    public long? SourceLineId { get; init; }

    public long? ShiftId { get; init; }

    /// <summary>The imported file that brought this stock in, if any.</summary>
    public long? ImportBatchId { get; init; }

    public string? Reason { get; init; }

    /// <summary>
    /// Lets a sale take more than there is. The caller says so only after checking that the
    /// user holds the permission to sell beyond the stock.
    /// </summary>
    public bool AllowBeyondStock { get; init; }
}

/// <summary>Moves goods to storage, or storage to goods, inside one branch.</summary>
public sealed record StockTransferRequest(
    int BranchId,
    StockLocation From,
    StockLocation To,
    IReadOnlyList<StockLine> Lines)
{
    public string? Reason { get; init; }
}

/// <summary>Holds goods for pending website orders, or lets them go.</summary>
public sealed record StockReserveRequest(int BranchId, IReadOnlyList<StockLine> Lines);

/// <summary>What one ledger line recorded.</summary>
public sealed record StockMovementResult(
    long MovementId,
    int VariantId,
    StockLocation Location,
    StockMovementType Type,
    int QuantityChange,
    int QuantityAfter,
    decimal UnitCost,
    bool CostUnknown,
    bool IsNegativeOverride);
