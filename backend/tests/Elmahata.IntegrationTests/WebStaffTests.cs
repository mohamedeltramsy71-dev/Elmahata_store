using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Users;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class WebStaffTests(ApiFactory factory) : AccessTest(factory)
{
    private const string Staff = "/api/v1/web-admin/staff";
    private const string Dashboard = "/api/v1/web-admin/dashboard";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public async Task Only_owner_manages_web_staff_and_overrides_are_limited_to_web_pages()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var desktop = await AddStaffAsync(UserType.DesktopStaff);
        var staff = await AddStaffAsync(UserType.WebStaff);
        using var client = Factory.CreateClient();
        var request = new CreateUserRequest { FullName = "New Web Staff", UserName = "new-web-staff", UserType = UserType.WebStaff };

        foreach (var user in new[] { desktop, staff })
        {
            await UseStaffAsync(client, user);
            using var forbidden = await client.PostAsJsonAsync(Staff, request, Token);
            forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            using var forbiddenPermissions = await client.PutAsJsonAsync(Staff + $"/{staff.Id}/permissions",
                Grant("WebDashboard.View"), Token);
            forbiddenPermissions.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await UseStaffAsync(client, owner);
        using var wrongType = await client.PostAsJsonAsync(Staff,
            new CreateUserRequest { FullName = "Desktop", UserName = "desktop-new", UserType = UserType.DesktopStaff }, Token);
        wrongType.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var created = await client.PostAsJsonAsync(Staff, request, Token);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var createdUser = await created.Content.ReadFromJsonAsync<CreatedUser>(Json, Token);
        createdUser.ShouldNotBeNull();
        createdUser.User.UserType.ShouldBe(UserType.WebStaff);
        createdUser.User.MustChangePassword.ShouldBeTrue();
        created.Headers.Location.ShouldNotBeNull();

        using var desktopTarget = await client.PutAsJsonAsync(Staff + $"/{desktop.Id}/permissions", Grant("WebDashboard.View"), Token);
        desktopTarget.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var desktopPermission = await client.PutAsJsonAsync(Staff + $"/{createdUser.User.Id}/permissions", Grant("Sales.View"), Token);
        desktopPermission.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var grants = await client.PutAsJsonAsync(Staff + $"/{createdUser.User.Id}/permissions", Grant("WebDashboard.View"), Token);
        grants.StatusCode.ShouldBe(HttpStatusCode.OK);
        var details = await grants.Content.ReadFromJsonAsync<UserDetails>(Json, Token);
        details.ShouldNotBeNull();
        details.Permissions.Select(item => item.Code).ShouldBe(new[] { "WebDashboard.View" });
    }

    [Fact]
    public async Task Dashboard_checks_identity_page_permission_and_store_branch()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var desktop = await AddStaffAsync(UserType.DesktopStaff);
        var staff = await AddStaffAsync(UserType.WebStaff);
        await SetPermissionAsync(staff.Id, "WebOrders.Approve", PermissionEffect.Allow);
        await SetPermissionAsync(desktop.Id, "WebDashboard.View", PermissionEffect.Allow);
        var (store, other, customerToken) = await ArrangeDashboardAsync();
        using var client = Factory.CreateClient();

        await ExpectAsync(client, Dashboard, HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        await ExpectAsync(client, Dashboard, HttpStatusCode.Unauthorized);
        await UseStaffAsync(client, desktop);
        await ExpectAsync(client, Dashboard + $"?branchId={store}", HttpStatusCode.Forbidden);
        await UseStaffAsync(client, staff);
        await ExpectAsync(client, Dashboard, HttpStatusCode.Forbidden);

        await SetPermissionAsync(staff.Id, "WebDashboard.View", PermissionEffect.Allow);
        var staffView = await client.GetFromJsonAsync<WebDashboardDetails>(Dashboard, Token);
        staffView.ShouldNotBeNull();
        staffView.BranchId.ShouldBe(store);
        staffView.Branches.Select(item => item.Id).ShouldBe(new[] { store });
        staffView.HoldMinutes.ShouldBeNull();
        staffView.Permissions.ShouldContain("WebOrders.Approve");
        await ExpectAsync(client, Dashboard + $"?branchId={other}", HttpStatusCode.Forbidden);
        await ExpectAsync(client, $"/api/v1/web-admin/settings/branches/{store}", HttpStatusCode.Forbidden);
        await ExpectAsync(client, "/api/v1/sale-invoices", HttpStatusCode.Forbidden);

        await UseStaffAsync(client, owner);
        var ownerView = await client.GetFromJsonAsync<WebDashboardDetails>(Dashboard + $"?branchId={other}", Token);
        ownerView.ShouldNotBeNull();
        ownerView.BranchId.ShouldBe(other);
        ownerView.StoreEnabled.ShouldBeFalse();
        ownerView.Branches.Select(item => item.Id).ShouldContain(store);
        ownerView.Branches.Select(item => item.Id).ShouldContain(other);
    }

    private async Task<(int Store, int Other, string CustomerToken)> ArrangeDashboardAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenGenerator>();
        var store = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var other = new Branch { Name = "Other active branch" };
        var customer = new Customer
        {
            FullName = "Store Customer", SearchName = "STORE CUSTOMER", Phone = "01012345678", NormalizedPhone = "+201012345678",
        };
        db.AddRange(other, customer);
        await db.SaveChangesAsync(Token);
        var account = new CustomerAccount { CustomerId = customer.Id, Email = "dashboard@example.test" };
        var access = tokens.Create();
        var now = Factory.Clock.UtcNow;
        db.AddRange(new WebStoreSettings { BranchId = store.Id, Enabled = true }, new RefreshToken
        {
            CustomerAccount = account, TokenHash = tokens.Hash(tokens.Create()), AccessTokenHash = tokens.Hash(access),
            CreatedAtUtc = now, ExpiresAtUtc = now.AddHours(2), AccessExpiresAtUtc = now.AddHours(1),
        });
        await db.SaveChangesAsync(Token);
        return (store.Id, other.Id, access);
    }

    private async Task UseStaffAsync(HttpClient client, User user)
    {
        await using var scope = CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(user).Value);
    }

    private static SetUserPermissionsRequest Grant(string code) => new()
    {
        Permissions = [new PermissionOverrideRequest { Code = code, Effect = PermissionEffect.Allow }],
    };

    private static async Task ExpectAsync(HttpClient client, string route, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(route, Token);
        response.StatusCode.ShouldBe(expected);
    }
}
