using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.WebStore;

public sealed class WebCheckoutRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MinLength(8, ErrorMessage = ValidationMessages.MinItems), MaxLength(8, ErrorMessage = ValidationMessages.MaxLength)]
    public byte[] CartVersion { get; init; } = [];

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? AddressId { get; init; }

    public WebCheckoutAddressRequest? Address { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ExtraListingVariantId { get; init; }

    [MaxLength(80, ErrorMessage = ValidationMessages.MaxLength)]
    public string? CouponCode { get; init; }
}

public sealed class WebCheckoutAddressRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string RecipientName { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(40, ErrorMessage = ValidationMessages.MaxLength)]
    public string Phone { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(40, ErrorMessage = ValidationMessages.MaxLength)]
    public string WhatsApp { get; init; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int GovernorateId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string City { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(400, ErrorMessage = ValidationMessages.MaxLength)]
    public string Address { get; init; } = string.Empty;

    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PostalCode { get; init; }
}

public sealed record WebCheckoutAddress(string RecipientName, string Phone, string WhatsApp,
    int GovernorateId, string City, string Address, string? PostalCode);

public sealed record WebCheckoutShipping(int CompanyId, string CompanyName, int GovernorateId,
    string GovernorateName, long RateId, decimal Fee);

public sealed record WebCheckoutLine(long ListingVariantId, int Quantity, bool IsExtra, decimal UnitPrice,
    decimal CouponDiscount, decimal NetAmount);

public sealed record WebCheckoutExtra(long ListingVariantId, string Title, string VariantName, decimal UnitPrice);

public sealed record WebCheckoutDetails(Guid Id, byte[] CartVersion, DateTime ExpiresAtUtc, WebCheckoutAddress Address,
    WebCheckoutShipping Shipping, IReadOnlyList<WebCheckoutLine> Lines, IReadOnlyList<WebCheckoutExtra> Extras,
    decimal GoodsGross, decimal GoodsNet, decimal Total, string Fingerprint);

public sealed record WebAssignedCoupon(string Code, DateTime StartsAtUtc, DateTime EndsAtUtc);
