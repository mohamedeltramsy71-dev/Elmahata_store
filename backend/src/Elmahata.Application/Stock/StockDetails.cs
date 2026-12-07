using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;

namespace Elmahata.Application.Stock;

/// <summary>One variant in one branch. The costs are null for whoever may not see them.</summary>
public sealed record StockListItem(
    int VariantId,
    int ProductId,
    string ProductName,
    string VariantName,
    string? PrimaryCode,
    int ReorderLevel,
    int GoodsQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    int StorageQuantity,
    bool IsLow,
    decimal? AverageCost,
    decimal? CompanyCost);

/// <summary>One line of the ledger.</summary>
public sealed record MovementItem(
    long Id,
    int VariantId,
    string VariantName,
    StockLocation Location,
    StockMovementType Type,
    int QuantityChange,
    int QuantityAfter,
    decimal? UnitCost,
    bool CostUnknown,
    bool IsNegativeOverride,
    DocumentType? SourceType,
    long? SourceId,
    Guid? TransferGroupId,
    string? Reason,
    DateTime CreatedAtUtc,
    int? CreatedById);

/// <summary>What one kind of movement added up to in a period.</summary>
public sealed record MovementSummaryItem(
    StockMovementType Type,
    int Count,
    int QuantityIn,
    int QuantityOut,
    decimal? NetValue);

/// <summary>What an adjustment or a transfer wrote to the ledger.</summary>
public sealed record StockOperationLine(
    long MovementId,
    int VariantId,
    StockLocation Location,
    StockMovementType Type,
    int QuantityChange,
    int QuantityAfter,
    decimal? UnitCost);
