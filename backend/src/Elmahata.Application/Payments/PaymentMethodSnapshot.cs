using Elmahata.Domain.Payments;

namespace Elmahata.Application.Payments;

internal sealed record PaymentMethodSnapshot(
    string Name,
    PaymentMethodKind Kind,
    bool IsActive,
    int DisplayOrder)
{
    public static PaymentMethodSnapshot Of(PaymentMethod method) =>
        new(method.Name, method.Kind, method.IsActive, method.DisplayOrder);
}
