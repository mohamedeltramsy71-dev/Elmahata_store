using System.Reflection;
using Elmahata.API.Controllers;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class Group5GateTests
{
    [Fact]
    public void Finance_endpoints_declare_catalog_permissions_and_posts_require_idempotency()
    {
        Type[] controllers =
        [
            typeof(CashboxController), typeof(WalletsController), typeof(ExpenseCategoriesController), typeof(ExpensesController),
            typeof(EmployeesController), typeof(PayrollController), typeof(FinanceReportsController),
        ];

        foreach (var controller in controllers)
        {
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(action => action.GetCustomAttributes<HttpMethodAttribute>().Any()).ToList();
            actions.ShouldNotBeEmpty(controller.Name);
            foreach (var action in actions)
            {
                string endpoint = $"{controller.Name}.{action.Name}";
                var permissions = action.GetCustomAttributes<HasPermissionAttribute>().ToList();
                permissions.ShouldNotBeEmpty(endpoint);
                foreach (var permission in permissions)
                {
                    var code = permission.Policy![HasPermissionAttribute.PolicyPrefix.Length..];
                    PermissionCatalog.All.Any(item => item.Code == code).ShouldBeTrue(endpoint);
                }

                action.IsDefined(typeof(IdempotentAttribute)).ShouldBe(action.IsDefined(typeof(HttpPostAttribute)), endpoint);
            }
        }
    }
}
