using System.Net;
using System.Reflection;
using Elmahata.API.Controllers;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class Group6GateTests
{
    [Fact]
    public void Campaign_and_coupon_writes_require_idempotency_and_all_endpoints_declare_permissions()
    {
        Type[] controllers = [typeof(ProductDiscountsController), typeof(WebDiscountsController), typeof(OffersController),
            typeof(CouponsController), typeof(PromotionReportsController)];
        foreach (var controller in controllers)
        {
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => new { Method = method, Routes = method.GetCustomAttributes<HttpMethodAttribute>().ToArray() })
                .Where(action => action.Routes.Length != 0).ToArray();
            actions.ShouldNotBeEmpty();
            foreach (var action in actions)
            {
                string name = $"{controller.Name}.{action.Method.Name}";
                var permissions = action.Method.GetCustomAttributes<HasPermissionAttribute>().Select(attribute =>
                    attribute.Policy![HasPermissionAttribute.PolicyPrefix.Length..]).ToArray();
                permissions.ShouldNotBeEmpty(name);
                permissions.ShouldAllBe(code => PermissionCatalog.All.Any(item => item.Code == code), name);
                bool write = action.Routes.Any(route => route.HttpMethods.Contains("PUT") ||
                    (route.HttpMethods.Contains("POST") && route.Template != "active" &&
                        route.Template?.EndsWith("/preview", StringComparison.Ordinal) != true));
                action.Method.IsDefined(typeof(IdempotentAttribute)).ShouldBe(write, name);
            }
        }
    }
}

[Collection(DatabaseTestGroup.Name)]
public sealed class Group6ReportAccessTests(ApiFactory factory) : CatalogTestBase(factory)
{
    [Fact]
    public async Task Report_permissions_separate_branch_view_export_and_print()
    {
        await SeedAsync();
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        int other;
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entry = await db.Users.SingleAsync(row => row.Id == staff.Id, Token);
            entry.BranchId = await db.Branches.Where(row => row.IsMain).Select(row => row.Id).SingleAsync(Token);
            var branch = new Elmahata.Domain.Branches.Branch { Name = "Other promotion branch" };
            db.Branches.Add(branch);
            await db.SaveChangesAsync(Token);
            staff.BranchId = entry.BranchId;
            other = branch.Id;
        }

        const string route = "/api/v1/reports/promotions";
        using var client = ClientOf(staff);
        using var noView = await client.GetAsync(route, Token);
        noView.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await SetPermissionAsync(staff.Id, "Reports.Promotions", PermissionEffect.Allow);
        using var own = await client.GetAsync(route, Token);
        own.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(own)).GetProperty("branchId").GetInt32().ShouldBe(staff.BranchId!.Value);
        using var foreign = await client.GetAsync($"{route}?branchId={other}", Token);
        foreign.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var deniedExport = await client.GetAsync($"{route}/export/xlsx", Token);
        deniedExport.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await SetPermissionAsync(staff.Id, "Reports.Export", PermissionEffect.Allow);
        using var exported = await client.GetAsync($"{route}/export/xlsx", Token);
        exported.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var deniedPrint = await client.GetAsync($"{route}/print", Token);
        deniedPrint.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await SetPermissionAsync(staff.Id, "Reports.Print", PermissionEffect.Allow);
        using var printed = await client.GetAsync($"{route}/print", Token);
        printed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
