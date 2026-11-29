using Elmahata.Application.Authorization;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Base class for tests that need the seeded permissions and some staff.</summary>
public abstract class AccessTest : DatabaseTest
{
    protected AccessTest(ApiFactory factory)
        : base(factory)
    {
    }

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected async Task SeedAsync()
    {
        await using var scope = CreateScope();

        await scope.ServiceProvider
            .GetRequiredService<DatabaseSeeder>()
            .SeedAsync(requireOwner: true, Token);
    }

    protected async Task<User> AddStaffAsync(
        UserType userType,
        bool isCashier = false,
        bool mustChangePassword = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            FullName = "Test Staff",
            UserName = $"staff-{Guid.NewGuid():N}",
            UserType = userType,
            MustChangePassword = mustChangePassword,
        };

        if (isCashier)
        {
            var role = await context.Roles.SingleAsync(item => item.Name == SystemRoles.Cashier, Token);
            user.UserRoles.Add(new UserRole { RoleId = role.Id });
        }

        context.Users.Add(user);
        await context.SaveChangesAsync(Token);

        return user;
    }

    /// <summary>The seeded owner, after replacing the temporary password.</summary>
    protected async Task<User> ReadyOwnerAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = await context.Users.SingleAsync(user => user.UserType == UserType.Owner, Token);
        owner.MustChangePassword = false;
        await context.SaveChangesAsync(Token);

        return owner;
    }

    protected async Task SetPermissionAsync(int userId, string code, PermissionEffect effect)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var permission = await context.Permissions.SingleAsync(item => item.Code == code, Token);
        context.UserPermissions.Add(
            new UserPermission { UserId = userId, PermissionId = permission.Id, Effect = effect });
        await context.SaveChangesAsync(Token);
    }

    protected async Task RemoveFromCashierRoleAsync(string code)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var link = await context.RolePermissions.SingleAsync(
            item => item.Role.Name == SystemRoles.Cashier && item.Permission.Code == code,
            Token);
        context.RolePermissions.Remove(link);
        await context.SaveChangesAsync(Token);
    }

    protected async Task DisableAsync(int userId)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await context.Users.SingleAsync(item => item.Id == userId, Token);
        user.IsActive = false;
        await context.SaveChangesAsync(Token);
    }

    protected async Task<UserAccess?> ReadAccessAsync(int userId)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider
            .GetRequiredService<PermissionService>()
            .GetAccessAsync(userId, Token);
    }
}
