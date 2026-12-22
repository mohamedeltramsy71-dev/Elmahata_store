using Elmahata.Domain.Common;
using Elmahata.Domain.Sales;

namespace Elmahata.Domain.WebStore;

public sealed class WebCorrection : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public long FulfillmentId { get; set; }
    public long ShippingOrderId { get; set; }
    public Guid CorrectionKey { get; set; }
    public string RequestDigest { get; set; } = string.Empty;
    public decimal GoodsRefund { get; set; }
    public decimal DeliveryFeeRefund { get; set; }
    public string? DeliveryRefundReason { get; set; }
    public int ActorId { get; set; }
    public DateTime PostedAtUtc { get; set; }
    public string Reason { get; set; } = string.Empty;
    public ICollection<WebReturnLine> Lines { get; } = [];
}

public sealed class WebReturnLine : IAppendOnly
{
    public long Id { get; set; }
    public long CorrectionId { get; set; }
    public WebCorrection Correction { get; set; } = null!;
    public long FulfillmentLineId { get; set; }
    public int Quantity { get; set; }
    public SaleReturnDisposition Disposition { get; set; }
    public decimal NetRefund { get; set; }
    public decimal RestoredCost { get; set; }
    public bool CostUnknown { get; set; }
    public string? Notes { get; set; }
    public ICollection<WebReturnUnit> Units { get; } = [];
}

public sealed class WebReturnUnit : IAppendOnly
{
    public long Id { get; set; }
    public long ReturnLineId { get; set; }
    public WebReturnLine Line { get; set; } = null!;
    public long FulfillmentUnitId { get; set; }
}
