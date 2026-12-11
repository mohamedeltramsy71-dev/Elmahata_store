using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Payments;

namespace Elmahata.Application.Payments;

public sealed class CreatePaymentMethodRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [EnumDataType(typeof(PaymentMethodKind), ErrorMessage = ValidationMessages.EnumValue)]
    public PaymentMethodKind Kind { get; init; } = PaymentMethodKind.Wallet;

    [Range(0, 1000, ErrorMessage = ValidationMessages.Range)]
    public int DisplayOrder { get; init; }
}

public sealed class UpdatePaymentMethodRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [EnumDataType(typeof(PaymentMethodKind), ErrorMessage = ValidationMessages.EnumValue)]
    public PaymentMethodKind Kind { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }

    [Range(0, 1000, ErrorMessage = ValidationMessages.Range)]
    public int DisplayOrder { get; init; }
}
