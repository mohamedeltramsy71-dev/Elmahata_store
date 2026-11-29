using Elmahata.Application.Authorization;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class PermissionServiceTests : AccessTest
{
    public PermissionServiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Owner_has_every_permission_even_a_denied_one()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        await SetPermissionAsync(owner.Id, "Sales.Create", PermissionEffect.Deny);

        var access = (await ReadAccessAsync(owner.Id)).ShouldNotBeNull();

        access.Permissions.Count.ShouldBe(PermissionCatalog.All.Count);
        access.Has("Sales.Create").ShouldBeTrue();
        access.Has("Users.Manage").ShouldBeTrue();
    }

    [Fact]
    public async Task Staff_have_their_roles_plus_allowed_minus_denied()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        await SetPermissionAsync(cashier.Id, "Reports.View", PermissionEffect.Allow);
        await SetPermissionAsync(cashier.Id, "Sales.Create", PermissionEffect.Deny);

        var access = (await ReadAccessAsync(cashier.Id)).ShouldNotBeNull();

        access.Has("Shifts.Open").ShouldBeTrue();
        access.Has("Reports.View").ShouldBeTrue();
        access.Has("Sales.Create").ShouldBeFalse();
        access.Permissions.Count.ShouldBe(SystemRoles.CashierPermissions.Count);
    }

    [Fact]
    public async Task Owner_only_permission_never_reaches_staff()
    {
        await SeedAsync();
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await SetPermissionAsync(staff.Id, "Users.Manage", PermissionEffect.Allow);

        var access = (await ReadAccessAsync(staff.Id)).ShouldNotBeNull();

        access.Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Website_staff_get_no_desktop_permission()
    {
        await SeedAsync();
        var staff = await AddStaffAsync(UserType.WebStaff, isCashier: true);
        await SetPermissionAsync(staff.Id, "Sales.Create", PermissionEffect.Allow);
        await SetPermissionAsync(staff.Id, "WebOrders.View", PermissionEffect.Allow);

        var access = (await ReadAccessAsync(staff.Id)).ShouldNotBeNull();

        access.Permissions.ShouldHaveSingleItem().ShouldBe("WebOrders.View");
    }

    [Fact]
    public async Task Disabled_user_has_no_permissions()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        await DisableAsync(cashier.Id);

        var access = (await ReadAccessAsync(cashier.Id)).ShouldNotBeNull();

        access.IsActive.ShouldBeFalse();
        access.Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_user_has_no_access()
    {
        (await ReadAccessAsync(12345)).ShouldBeNull();
    }
}
