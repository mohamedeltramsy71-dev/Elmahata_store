using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;

namespace Elmahata.Application.Stock;

/// <summary>One piece to register. The numbers are cleaned and checked by the service.</summary>
public sealed record UnitEntry(
    int VariantId,
    string Serial1,
    string? Serial2,
    ProductUnitCondition Condition,
    decimal UnitCost)
{
    public string? ConditionNotes { get; init; }

    public long? PurchaseLineId { get; init; }

    public DateTime? WarrantyEndsAtUtc { get; init; }
}

/// <summary>Pieces coming into one location of a branch by a purchase or an opening balance.</summary>
public sealed record RegisterUnitsRequest(
    int BranchId,
    StockMovementType Type,
    StockLocation Location,
    IReadOnlyList<UnitEntry> Units)
{
    public DocumentType? SourceType { get; init; }

    public long? SourceId { get; init; }

    public long? ShiftId { get; init; }

    /// <summary>The imported file that brought these pieces in, if any.</summary>
    public long? ImportBatchId { get; init; }

    public string? Reason { get; init; }
}

/// <summary>What was saved for one piece. Reused is true when an old record of it came back.</summary>
public sealed record RegisteredUnit(
    long UnitId,
    int VariantId,
    string Serial1,
    string? Serial2,
    StockLocation Location,
    bool Reused,
    long MovementId);
