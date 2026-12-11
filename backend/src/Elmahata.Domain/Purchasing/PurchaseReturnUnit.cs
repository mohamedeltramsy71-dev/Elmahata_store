using Elmahata.Domain.Inventory;

namespace Elmahata.Domain.Purchasing;

/// <summary>Serialized unit returned on a purchase return line.</summary>
public class PurchaseReturnUnit
{
    public long PurchaseReturnLineId { get; init; }

    public PurchaseReturnLine PurchaseReturnLine { get; init; } = null!;

    public long ProductUnitId { get; init; }

    public ProductUnit ProductUnit { get; init; } = null!;
}
