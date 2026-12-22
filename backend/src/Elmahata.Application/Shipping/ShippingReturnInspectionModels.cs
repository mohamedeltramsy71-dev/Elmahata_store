using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.Shipping;

public sealed class InspectShippingReturnRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public ShippingReturnInspectionLineRequest[]? Lines { get; init; }
}

public sealed class ShippingReturnInspectionLineRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int SourceLineNo { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [EnumDataType(typeof(SaleReturnDisposition), ErrorMessage = ValidationMessages.EnumValue)]
    public SaleReturnDisposition Disposition { get; init; }

    public InspectedShippingUnit[] Units { get; init; } = [];

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }
}

public sealed class InspectedShippingUnit
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Serial1 { get; init; } = string.Empty;

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Serial2 { get; init; }
}

public sealed class AssignShippingRefusalLossRequest
{
    [EnumDataType(typeof(RefusalLossBearer), ErrorMessage = ValidationMessages.EnumValue)]
    public RefusalLossBearer LossBearer { get; init; }
}

public sealed record ShippingReturnInspectionLine(int SourceLineNo, int Quantity, SaleReturnDisposition Disposition,
    IReadOnlyList<long> ProductUnitIds, string? Notes);

public sealed record ShippingReturnInspection(SaleShipment Shipment, long ReturnId, DateTime? ReceivedAtUtc, int? ReceivedById,
    DateTime? InspectedAtUtc, RefusalLossBearer? LossBearer, int? DecidedById, DateTime? CostsConfirmedAtUtc,
    IReadOnlyList<ShippingReturnInspectionLine> Lines, decimal? CustomerChargeForReview = null);
