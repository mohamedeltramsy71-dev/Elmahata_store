using Elmahata.Application.Branches;

namespace Elmahata.API.Branches;

internal static class BranchRegistration
{
    public static IServiceCollection AddBranchManagement(this IServiceCollection services)
    {
        services.AddScoped<BranchReader>();
        services.AddScoped<BranchService>();

        return services;
    }
}
