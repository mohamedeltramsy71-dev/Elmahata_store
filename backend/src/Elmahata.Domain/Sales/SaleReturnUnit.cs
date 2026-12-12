namespace Elmahata.Domain.Sales;

/// <summary>A link to the exact serialized sale event being reversed.</summary>
public class SaleReturnUnit
{
    public long ReturnLineId { get; init; }

    public SaleReturnLine ReturnLine { get; init; } = null!;

    public long OriginalSaleLineId { get; init; }

    public long SaleLineUnitId { get; init; }

    public SaleLineUnit SaleLineUnit { get; init; } = null!;
}
