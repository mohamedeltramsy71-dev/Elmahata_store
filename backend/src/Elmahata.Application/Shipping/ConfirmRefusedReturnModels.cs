using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Application.Sales;

namespace Elmahata.Application.Shipping;

public sealed class ShippingReturnPostingRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string MachineKey { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    public PostSalePaymentRequest? Refund { get; init; }
}

public sealed record PostedRefusedReturn(SaleShipment Shipment, long ShipmentReturnId, SaleReturnDetails SaleReturn,
    decimal CodReleased, decimal RefusalCharge);
