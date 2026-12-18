using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public sealed class PostSaleRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string MachineKey { get; init; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CustomerId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<PostSaleLineRequest?> Lines { get; init; } = [];

    [EnumDataType(typeof(SaleDiscountMode), ErrorMessage = ValidationMessages.EnumValue)]
    public SaleDiscountMode DiscountMode { get; init; } = SaleDiscountMode.Amount;

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal DiscountInput { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PriceOverrideReason { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? NegativeStockReason { get; init; }

    public PostSaleDeliveryRequest? Delivery { get; init; }

    /// <summary>The total the cashier last accepted from the preview or a price-change response.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public decimal? ExpectedTotal { get; init; }

    /// <summary>The fingerprint returned by the last preview or repricing response.</summary>
    [MaxLength(64, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ExpectedQuoteFingerprint { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal AccountCreditToUse { get; init; }

    public IReadOnlyList<PostSalePaymentRequest?>? Payments { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }
}

public sealed class PostSaleLineRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int VariantId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? ExpectedCatalogUnitPrice { get; init; }

    /// <summary>The cashier's optional manual price. Leave empty to apply server pricing.</summary>
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? ChargedUnitPrice { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ScannedCode { get; init; }

    public IReadOnlyList<long>? ProductUnitIds { get; init; }
}

public sealed class PostSalePaymentRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int PaymentMethodId { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal Amount { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? WalletReference { get; init; }
}

public sealed class PostSaleDeliveryRequest
{
    public SaleShippingRateSelection? Shipping { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal Fee { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string RecipientName { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(EgyptianPhone.MaxInputLength, ErrorMessage = ValidationMessages.MaxLength)]
    public string RecipientPhone { get; init; } = string.Empty;

    // Kept for older clients; the approved governorate name comes from Shipping.
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Governorate { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string City { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Address { get; init; } = string.Empty;

    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PostalCode { get; init; }
}
