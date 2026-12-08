using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

public sealed record StockCountListItem(
    int Id,
    int BranchId,
    string Number,
    StockLocation Location,
    StockCountScope Scope,
    int? CategoryId,
    StockCountStatus Status,
    int LineCount,
    DateTime StartedAtUtc,
    int StartedById,
    DateTime? PostedAtUtc,
    int? PostedById,
    string? Notes);

public sealed record StockCountLineItem(
    long Id,
    int VariantId,
    string VariantName,
    bool IsSerialTracked,
    int SystemQuantity,
    int? CountedQuantity,
    int? Difference,
    DateTime? CountedAtUtc,
    int? CountedById,
    string? Reason,
    int ScannedUnits);

public sealed record StockCountLinesResult(
    int CountedLines,
    int TotalLines,
    IReadOnlyList<StockCountLineItem> Lines);

public sealed record StockCountPostResult(
    StockCountListItem Count,
    int LinesWithDifference,
    int Movements,
    int UnitsWrittenOff);

public sealed record StockCountDetails(StockCountListItem Count, IReadOnlyList<StockCountLineItem> Lines);
