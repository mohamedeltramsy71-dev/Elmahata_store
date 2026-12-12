using System.Reflection;
using Elmahata.API.Controllers;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class Group4GateTests
{
    [Fact]
    public void Group4_endpoints_use_catalog_permissions_and_financial_writes_require_idempotency()
    {
        Type[] controllers =
        [
            typeof(CustomersController), typeof(CustomerPaymentsController), typeof(SaleInvoicesController),
            typeof(SaleReturnsController), typeof(ExchangesController), typeof(SaleMovementController),
        ];

        foreach (var controller in controllers)
        {
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(action => action.IsDefined(typeof(HttpMethodAttribute)));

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

                bool financialWrite = action.IsDefined(typeof(HttpPostAttribute))
                    && controller != typeof(CustomersController)
                    && action.Name != nameof(SaleInvoicesController.Preview);
                action.IsDefined(typeof(IdempotentAttribute)).ShouldBe(financialWrite, endpoint);
            }
        }
    }
}
