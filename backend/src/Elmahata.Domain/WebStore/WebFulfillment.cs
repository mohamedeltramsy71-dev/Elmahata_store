using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public sealed class WebFulfillment : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public long AttemptId { get; set; }
    public long ShippingOrderId { get; set; }
    public int ExecutedById { get; set; }
    public DateTime ExecutedAtUtc { get; set; }
    public ICollection<WebFulfillmentLine> Lines { get; } = [];
}

public sealed class WebFulfillmentLine : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long FulfillmentId { get; set; }
    public long PriceLineId { get; set; }
    public int VariantId { get; set; }
    public int Quantity { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TotalCost { get; set; }
    public bool CostUnknown { get; set; }
    public bool SerialTracked { get; set; }
    public ICollection<WebFulfillmentUnit> Units { get; } = [];
}

public sealed class WebFulfillmentUnit : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long FulfillmentId { get; set; }
    public long FulfillmentLineId { get; set; }
    public long ProductUnitId { get; set; }
    public string Serial1Snapshot { get; set; } = string.Empty;
    public string? Serial2Snapshot { get; set; }
    public decimal ActualCost { get; set; }
    public decimal NetShare { get; set; }
}
