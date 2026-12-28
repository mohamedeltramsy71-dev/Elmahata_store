using Elmahata.Application.Authorization;
using Elmahata.Domain.Identity;
using Shouldly;

namespace Elmahata.UnitTests.Authorization;

public class PermissionCatalogTests
{
    [Fact]
    public void Codes_are_unique()
    {
        var all = PermissionCatalog.All;

        all.Select(permission => permission.Code).Distinct().Count().ShouldBe(all.Count);
    }

    [Fact]
    public void Catalog_has_every_desktop_and_web_permission()
    {
        var all = PermissionCatalog.All;

        all.Count(permission => permission.Scope == PermissionScope.Desktop).ShouldBe(154);
        all.Count(permission => permission.Scope == PermissionScope.Web).ShouldBe(52);
        all.ShouldContain(permission => permission.Scope == PermissionScope.Web && permission.Code == "WebReturns.View");
        all.ShouldContain(permission => permission.Scope == PermissionScope.Web && permission.Code == "WebReturns.Create");
        all.ShouldContain(permission => permission.Scope == PermissionScope.Desktop && permission.Code == "ShippingOrders.CloseWeb"
            && !permission.IsOwnerOnly);
        SystemRoles.CashierPermissions.ShouldNotContain("ShippingOrders.CloseWeb");
    }

    [Fact]
    public void Service_provider_operations_and_reporting_are_independently_grantable()
    {
        foreach (var code in new[] { "ServiceProviders.TopUp", "ServiceProviders.CloseDay", "ServiceProviders.Correct", "Reports.ServiceProviders" })
        {
            var permission = PermissionCatalog.All.Single(permission => permission.Code == code);
            permission.Scope.ShouldBe(PermissionScope.Desktop);
            permission.IsOwnerOnly.ShouldBeFalse();
            SystemRoles.CashierPermissions.ShouldNotContain(code);
        }
    }

    [Fact]
    public void Only_the_agreed_permissions_are_owner_only()
    {
        var ownerOnly = PermissionCatalog.All
            .Where(permission => permission.IsOwnerOnly)
            .Select(permission => permission.Code)
            .ToArray();

        string[] expected =
        [
            "Users.Manage",
            "ActivityLogs.View",
            "Terminals.Manage",
            "Shifts.CloseAny",
            "Sales.SellBelowMinPrice",
            "Sales.SellBeyondStock",
            "Imports.Run",
            "ShippingOrders.AssignRefusalLoss",
            "WebRefunds.ResolveRefusal",
            "Suppliers.ViewIdentity",
            "SupplierAccounts.Adjust",
        ];

        ownerOnly.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public void Cashier_defaults_are_regular_desktop_permissions()
    {
        var defaults = SystemRoles.CashierPermissions
            .Select(code => PermissionCatalog.All.Single(permission => permission.Code == code))
            .ToList();

        defaults.Count.ShouldBe(11);
        defaults.ShouldAllBe(permission =>
            permission.Scope == PermissionScope.Desktop && !permission.IsOwnerOnly);
    }

    [Fact]
    public void Catalog_and_stock_permissions_exist_and_the_cashier_gets_none_of_them()
    {
        string[] added =
        [
            "Products.ChangePrice",
            "Products.ViewCost",
            "VariantAttributes.View",
            "VariantAttributes.Manage",
            "Stock.Transfer",
            "SerialUnits.View",
            "SerialUnits.Manage",
            "Reports.Products",
            "Imports.Run",
            "Sales.SellBeyondStock",
        ];

        var desktop = PermissionCatalog.All
            .Where(permission => permission.Scope == PermissionScope.Desktop)
            .Select(permission => permission.Code)
            .ToList();

        added.ShouldBeSubsetOf(desktop);
        SystemRoles.CashierPermissions.Intersect(added).ShouldBeEmpty();
    }

    [Fact]
    public void Purchasing_and_supplier_permissions_exist_and_the_cashier_gets_none_of_them()
    {
        string[] added =
        [
            "Suppliers.ViewIdentity",
            "SupplierAccounts.View",
            "SupplierAccounts.Adjust",
            "SupplierPayments.Void",
            "Purchases.Cancel",
            "Reports.Suppliers",
        ];

        var desktop = PermissionCatalog.All
            .Where(permission => permission.Scope == PermissionScope.Desktop)
            .Select(permission => permission.Code)
            .ToList();

        added.ShouldBeSubsetOf(desktop);
        SystemRoles.CashierPermissions.Intersect(added).ShouldBeEmpty();
    }

    [Fact]
    public void Financial_actions_are_independent_and_not_granted_to_cashiers_by_default()
    {
        string[] finance =
        [
            "Cashbox.Activate",
            "Cashbox.ManageAccounts",
            "Cashbox.Reconcile",
            "Cashbox.Transfer",
            "Cashbox.UseOtherDrawer",
            "Cashbox.Reverse",
            "Expenses.ManageCategories",
            "Expenses.Reverse",
            "Employees.ManageSalary",
            "Employees.Advance",
            "Employees.ReverseAdvance",
            "Payroll.View",
            "Payroll.Approve",
            "Payroll.Pay",
            "Payroll.ReversePayment",
            "Reports.Finance",
            "Reports.Employees",
        ];

        finance.ShouldBeSubsetOf(PermissionCatalog.All.Where(p => p.Scope == PermissionScope.Desktop)
            .Select(p => p.Code).ToArray());
        SystemRoles.CashierPermissions.Intersect(finance).ShouldBeEmpty();
    }

    [Fact]
    public void Values_fit_the_database_columns()
    {
        PermissionCatalog.All.ShouldAllBe(permission =>
            permission.Code.StartsWith(permission.Page + ".", StringComparison.Ordinal)
            && permission.Code.Length <= 100
            && permission.Module.Length <= 50
            && permission.Page.Length <= 50
            && permission.NameAr.Length <= 150);
    }
}
