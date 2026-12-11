using Elmahata.Application.Payments;

namespace Elmahata.API.Payments;

internal static class PaymentMethodRegistration
{
    public static IServiceCollection AddPaymentMethods(this IServiceCollection services)
    {
        services.AddScoped<PaymentMethodReader>();
        services.AddScoped<PaymentMethodService>();

        return services;
    }
}
