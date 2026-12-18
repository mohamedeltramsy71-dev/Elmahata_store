using Elmahata.Domain.Common;
using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Shipping;

public enum ShippingSourceKind : byte { Cashier = 1, Web = 2 }

public enum ShippingEventKind : byte
{
    Created = 1, Dispatched, Cancelled, Delivered, Refused, ReturnReceived, ReturnConfirmed,
    DeliveryReview, RefusalCostsConfirmed,
}

public enum ShippingCustomerEffectKind : byte { CodAssigned = 1, CodReleased, RefusalCharge }

public sealed class ShippingCompany : AuditableEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? ContactName { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class Governorate
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class ShippingRate
{
    public long Id { get; set; }
    public int CompanyId { get; set; }
    public int GovernorateId { get; set; }
    public decimal Amount { get; set; }
    public DateTime EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ShippingOrder : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public string Number { get; set; } = string.Empty;
    public ShippingSourceKind SourceKind { get; set; }
    public long? SaleInvoiceId { get; set; }
    public Guid? WebOrderKey { get; set; }
    public long? PriceDocumentId { get; set; }
    public int CustomerId { get; set; }
    public int CompanyId { get; set; }
    public long RateId { get; set; }
    public int GovernorateId { get; set; }
    public ShippingStatus Status { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedById { get; set; }

    public string CompanyNameSnapshot { get; set; } = string.Empty;
    public string GovernorateSnapshot { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public string RecipientName { get; set; } = string.Empty;
    public string RecipientPhone { get; set; } = string.Empty;
    public decimal GoodsNet { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal Total { get; set; }
    public decimal PaidAtDispatch { get; set; }
    public decimal CreditOffset { get; set; }
    public decimal CodExpected { get; set; }

    public string? TrackingNo { get; set; }
    public DateTime? DispatchedAtUtc { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public DateTime? RefusedAtUtc { get; set; }
    public DateTime? ReturnedAtUtc { get; set; }
    public decimal? CodCollected { get; set; }
    public DateTime LastEventAtUtc { get; set; }
}

public sealed class ShippingEvent : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ShippingOrderId { get; set; }
    public ShippingEventKind EventType { get; set; }
    public ShippingStatus FromStatus { get; set; }
    public ShippingStatus ToStatus { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public int ActorId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? ExternalReference { get; set; }
}

public sealed class ShipmentReturn : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ShippingOrderId { get; set; }
    public long RefusalEventId { get; set; }
    public decimal? OutboundActual { get; set; }
    public decimal? ReturnActual { get; set; }
    public DateTime? CostsConfirmedAtUtc { get; set; }
    public RefusalLossBearer? LossBearer { get; set; }
    public int? DecidedById { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime? ReceivedAtUtc { get; set; }
    public int? ReceivedById { get; set; }
    public DateTime? InspectedAtUtc { get; set; }
    public long? SaleReturnId { get; set; }
    public string? WebCorrectionKey { get; set; }
}

public sealed class ShipmentReturnLine : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ReturnId { get; set; }
    public int SourceLineNo { get; set; }
    public long? SaleInvoiceLineId { get; set; }
    public long? PriceLineId { get; set; }
    public int Quantity { get; set; }
    public SaleReturnDisposition Disposition { get; set; }
    public long? SaleReturnLineId { get; set; }
    public long[] ProductUnitIds { get; set; } = [];
    public string? Notes { get; set; }
}

public sealed class ShippingCustomerEffect : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int CustomerId { get; set; }
    public long ShippingOrderId { get; set; }
    public long EventId { get; set; }
    public ShippingCustomerEffectKind Kind { get; set; }
    public decimal SignedAmount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedById { get; set; }
}
