using System.Reflection;
using Elmahata.API.Controllers;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class Group3GateTests
{
    private static readonly Type[] Group3Controllers =
    [
        typeof(PaymentMethodsController),
        typeof(SuppliersController),
        typeof(PurchaseInvoicesController),
        typeof(PurchaseReturnsController),
        typeof(SupplierPaymentsController),
        typeof(SupplierAccountsController),
        typeof(SupplierReportsController),
    ];

    [Fact]
    public void Every_group3_endpoint_requires_an_explicit_permission()
    {
        foreach (var controller in Group3Controllers)
        {
            var actions = controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any());

            foreach (var action in actions)
            {
                action.GetCustomAttributes<HasPermissionAttribute>().ShouldNotBeEmpty(
                    $"{controller.Name}.{action.Name} must declare [HasPermission].");
            }
        }
    }

    [Fact]
    public void Every_group3_financial_write_endpoint_is_idempotent()
    {
        (Type Controller, string Action)[] expected =
        [
            (typeof(PurchaseInvoicesController), nameof(PurchaseInvoicesController.Create)),
            (typeof(PurchaseInvoicesController), nameof(PurchaseInvoicesController.Cancel)),
            (typeof(PurchaseReturnsController), nameof(PurchaseReturnsController.Create)),
            (typeof(SupplierPaymentsController), nameof(SupplierPaymentsController.Create)),
            (typeof(SupplierPaymentsController), nameof(SupplierPaymentsController.Void)),
            (typeof(SupplierAccountsController), nameof(SupplierAccountsController.Adjust)),
        ];

        foreach (var (controller, actionName) in expected)
        {
            var method = controller.GetMethod(actionName);
            method.ShouldNotBeNull($"{controller.Name}.{actionName} was not found.");
            method.GetCustomAttributes<IdempotentAttribute>().ShouldNotBeEmpty(
                $"{controller.Name}.{actionName} must declare [Idempotent].");
        }
    }

    [Fact]
    public void Every_group3_read_endpoint_is_not_idempotent()
    {
        foreach (var controller in Group3Controllers)
        {
            var getActions = controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<HttpGetAttribute>().Any());

            foreach (var action in getActions)
            {
                action.GetCustomAttributes<IdempotentAttribute>().ShouldBeEmpty(
                    $"{controller.Name}.{action.Name} is a GET action and must not declare [Idempotent].");
            }
        }
    }

    [Fact]
    public void Sensitive_group3_permissions_are_owner_only()
    {
        var ownerOnlyCodes = new[] { "Suppliers.ViewIdentity", "SupplierAccounts.Adjust" };

        foreach (var code in ownerOnlyCodes)
        {
            var def = PermissionCatalog.All.SingleOrDefault(p => p.Code == code);
            def.ShouldNotBeNull($"Permission {code} must exist in PermissionCatalog.");
            def.IsOwnerOnly.ShouldBeTrue($"Permission {code} must be IsOwnerOnly.");
        }
    }
}