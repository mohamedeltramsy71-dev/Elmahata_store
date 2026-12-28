using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.WebStore;

public sealed class WebOrderRejectRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class WebOrderRequoteRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CompanyId { get; init; }

    public bool RemoveCoupon { get; init; }

    public WebOrderRequoteAddressRequest? Address { get; init; }
}

public sealed class WebOrderRequoteAddressRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int GovernorateId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string City { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(400, ErrorMessage = ValidationMessages.MaxLength)]
    public string Address { get; init; } = string.Empty;
}

public sealed class WebOrderAcceptQuoteRequest
{
    public Guid QuoteId { get; init; }
}

public sealed record WebOrderChange(Guid Id, WebOrderStatus Status, DateTime ExpiresAtUtc);
public sealed record WebOrderExpiry(int BranchId, long OrderId);
public sealed record WebOrderReviewItem(long Id, Guid PublicId, string Number, WebOrderStatus Status, DateTime ExpiresAtUtc);

public sealed record WebOrderAdminDetails(long Id, Guid PublicId, int BranchId, string Number, WebOrderStatus Status,
    DateTime SubmittedAtUtc, DateTime ExpiresAtUtc, bool AwaitingQuoteApproval, WebOrderAdminReservation Reservation,
    IReadOnlyList<WebOrderAdminLine> Lines, WebCheckoutShipping Shipping, decimal GoodsNet, decimal Total,
    WebOrderMoney Payments, bool HasPendingPaymentProof, WebOrderAdminShipment? Shipment);

public sealed record WebOrderAdminReservation(int AttemptNo, bool IsCurrent, DateTime AcceptedAtUtc,
    WebBenefitStatus? Status, DateTime? ExpiresAtUtc);

public sealed record WebOrderAdminLine(long PriceLineId, long ListingVariantId, string ProductName,
    string VariantLabel, string? Sku, int Quantity, decimal UnitPrice, decimal NetAmount);

public sealed record WebOrderAdminShipment(long Id, string Number, ShippingStatus Status, string? TrackingNo,
    DateTime? DispatchedAtUtc, DateTime? DeliveredAtUtc, decimal PaidAtDispatch, decimal CodExpected);
