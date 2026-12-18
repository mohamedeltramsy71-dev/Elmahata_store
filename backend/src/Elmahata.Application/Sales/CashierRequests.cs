using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public sealed class CashierItemSearchQuery
{
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Q { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class CashierItemLookupQuery
{
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Code { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Serial { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }
}

public sealed class SalePreviewRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CustomerId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<SalePreviewLineRequest?> Lines { get; init; } = [];

    public SaleDiscountMode DiscountMode { get; init; } = SaleDiscountMode.Amount;

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal DiscountInput { get; init; }

    public bool IsDelivery { get; init; }
    public ShippingRateSelection? Shipping { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal DeliveryFee { get; init; }
}

public sealed class SalePreviewLineRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int VariantId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? ChargedUnitPrice { get; init; }

    public IReadOnlyList<long>? ProductUnitIds { get; init; }
}
