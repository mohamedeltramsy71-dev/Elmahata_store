using Elmahata.Application.Authorization;
using Elmahata.Application.Roles;
using Elmahata.Application.Users;

namespace Elmahata.API.Users;

internal static class UserManagementRegistration
{
    public static IServiceCollection AddUserManagement(this IServiceCollection services)
    {
        services.AddScoped<UserReader>();
        services.AddScoped<UserService>();
        services.AddScoped<RoleReader>();
        services.AddScoped<RoleService>();
        services.AddScoped<PermissionListService>();

        return services;
    }
}
