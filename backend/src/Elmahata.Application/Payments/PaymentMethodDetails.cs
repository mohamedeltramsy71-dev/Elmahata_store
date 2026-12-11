using Elmahata.Domain.Payments;

namespace Elmahata.Application.Payments;

public sealed record PaymentMethodDetails(
    int Id,
    string Name,
    PaymentMethodKind Kind,
    bool IsSystem,
    bool IsActive,
    int DisplayOrder)
{
    public static PaymentMethodDetails Of(PaymentMethod method)
    {
        ArgumentNullException.ThrowIfNull(method);

        return new PaymentMethodDetails(
            method.Id,
            method.Name,
            method.Kind,
            method.IsSystem,
            method.IsActive,
            method.DisplayOrder);
    }
}
