using Elmahata.Domain.Inventory;

namespace Elmahata.Domain.Sales;

/// <summary>A serialized piece's immutable snapshot for one sale.</summary>
public class SaleLineUnit
{
    public long Id { get; init; }

    public long SaleLineId { get; init; }

    public SaleInvoiceLine SaleLine { get; init; } = null!;

    public long ProductUnitId { get; init; }

    public ProductUnit ProductUnit { get; init; } = null!;

    public string Serial1Snapshot { get; init; } = string.Empty;

    public string? Serial2Snapshot { get; init; }

    public ProductUnitCondition ConditionSnapshot { get; init; }

    public decimal UnitCost { get; init; }

    public decimal NetAmount { get; init; }

    public DateTime? WarrantyEndsAtUtc { get; init; }
}
