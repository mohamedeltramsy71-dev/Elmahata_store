using System.Reflection;
using Elmahata.API.Controllers;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>
/// Pins every endpoint of group 2 (products and stock): the permission it asks for and whether it is
/// idempotent. Adding or changing an endpoint of these controllers has to update this table on purpose.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public class Group2GateTests : AccessTest
{
    private static readonly string[] Group2Controllers =
    [
        "BrandsController",
        "CategoriesController",
        "CodesController",
        "ImportsController",
        "ProductsController",
        "SerialUnitsController",
        "StockController",
        "StockCountsController",
        "VariantAttributesController",
        "VariantsController",
    ];

    private static readonly (string Controller, string Action, string Permission, bool Idempotent)[] Expected =
    [
        ("CategoriesController", "Tree", "Categories.View", false),
        ("CategoriesController", "Create", "Categories.Create", false),
        ("CategoriesController", "Update", "Categories.Update", false),
        ("CategoriesController", "Delete", "Categories.Delete", false),
        ("BrandsController", "List", "Brands.View", false),
        ("BrandsController", "Create", "Brands.Create", false),
        ("BrandsController", "Update", "Brands.Update", false),
        ("BrandsController", "Delete", "Brands.Delete", false),
        ("VariantAttributesController", "List", "VariantAttributes.View", false),
        ("VariantAttributesController", "Create", "VariantAttributes.Manage", false),
        ("VariantAttributesController", "Update", "VariantAttributes.Manage", false),
        ("VariantAttributesController", "AddValue", "VariantAttributes.Manage", false),
        ("VariantAttributesController", "UpdateValue", "VariantAttributes.Manage", false),
        ("ProductsController", "List", "Products.View", false),
        ("ProductsController", "Get", "Products.View", false),
        ("ProductsController", "Create", "Products.Create", false),
        ("ProductsController", "Update", "Products.Update", false),
        ("ProductsController", "UpdateOptions", "Products.Update", false),
        ("ProductsController", "CreateVariant", "Products.Create", false),
        ("VariantsController", "Lookup", "Products.View", false),
        ("VariantsController", "Search", "Products.View", false),
        ("VariantsController", "LabelData", "Products.Print", false),
        ("VariantsController", "AddCode", "Products.Update", false),
        ("VariantsController", "Update", "Products.Update", false),
        ("CodesController", "Deactivate", "Products.Update", false),
        ("StockController", "List", "Stock.View", false),
        ("StockController", "Low", "Stock.View", false),
        ("StockController", "Movements", "Stock.View", false),
        ("StockController", "Summary", "Stock.View", false),
        ("StockController", "Adjust", "Stock.Adjust", true),
        ("StockController", "Transfer", "Stock.Transfer", true),
        ("SerialUnitsController", "List", "SerialUnits.View", false),
        ("SerialUnitsController", "Lookup", "SerialUnits.View", false),
        ("SerialUnitsController", "Get", "SerialUnits.View", false),
        ("SerialUnitsController", "Register", "SerialUnits.Manage", true),
        ("SerialUnitsController", "Move", "Stock.Transfer", true),
        ("StockCountsController", "List", "Stocktake.View", false),
        ("StockCountsController", "Get", "Stocktake.View", false),
        ("StockCountsController", "Start", "Stocktake.Create", true),
        ("StockCountsController", "Cancel", "Stocktake.Create", true),
        ("StockCountsController", "SaveLines", "Stocktake.Create", true),
        ("StockCountsController", "Post", "Stocktake.Approve", true),
        ("ImportsController", "Template", "Imports.Run", false),
        ("ImportsController", "List", "Imports.Run", false),
        ("ImportsController", "Get", "Imports.Run", false),
        ("ImportsController", "Preview", "Imports.Run", true),
        ("ImportsController", "Apply", "Imports.Run", true),
    ];

    public Group2GateTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public void Group_2_actions_are_exactly_the_pinned_ones_with_their_permissions()
    {
        var found = Actions()
            .Select(action => $"{action.Type.Name}.{action.Method.Name}|{PermissionOf(action.Type, action.Method)}|{action.Method.GetCustomAttributes<IdempotentAttribute>().Any()}")
            .Order()
            .ToList();
        var expected = Expected
            .Select(item => $"{item.Controller}.{item.Action}|{item.Permission}|{item.Idempotent}")
            .Order()
            .ToList();

        found.ShouldBe(expected);
    }

    [Fact]
    public void The_pinned_table_has_no_duplicates()
    {
        Expected.Select(item => $"{item.Controller}.{item.Action}").Distinct().Count().ShouldBe(Expected.Length);
    }

    [Fact]
    public void Every_pinned_permission_is_in_the_catalog()
    {
        var catalog = PermissionCatalog.All.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);

        Expected.Select(item => item.Permission).Distinct().Where(code => !catalog.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void Imports_are_owner_only()
    {
        var run = PermissionCatalog.All.Single(item => item.Code == "Imports.Run");

        run.IsOwnerOnly.ShouldBeTrue();
        Expected.Where(item => item.Controller == "ImportsController")
            .Select(item => item.Permission)
            .Distinct()
            .ShouldBe(["Imports.Run"]);
    }

    [Fact]
    public void Every_write_that_moves_stock_is_idempotent()
    {
        var unprotected = Actions()
            .Where(action => action.Method.GetCustomAttributes<HttpPostAttribute>().Any())
            .Where(action => PermissionOf(action.Type, action.Method) is "Stock.Adjust" or "Stock.Transfer" or "Stocktake.Approve")
            .Where(action => !action.Method.GetCustomAttributes<IdempotentAttribute>().Any())
            .Select(action => $"{action.Type.Name}.{action.Method.Name}")
            .ToList();

        unprotected.ShouldBeEmpty();
    }

    [Fact]
    public void Every_read_action_of_group_2_is_a_get_without_idempotency()
    {
        var wrong = Actions()
            .Where(action => action.Method.GetCustomAttributes<HttpGetAttribute>().Any())
            .Where(action => action.Method.GetCustomAttributes<IdempotentAttribute>().Any())
            .Select(action => $"{action.Type.Name}.{action.Method.Name}")
            .ToList();

        wrong.ShouldBeEmpty();
    }

    private static string PermissionOf(Type type, MethodInfo method)
    {
        var codes = method.GetCustomAttributes<HasPermissionAttribute>(inherit: true)
            .Concat(type.GetCustomAttributes<HasPermissionAttribute>(inherit: true))
            .Select(attribute => attribute.Policy![HasPermissionAttribute.PolicyPrefix.Length..])
            .Distinct()
            .ToList();

        return codes.Count == 1 ? codes[0] : $"<{codes.Count} permissions>";
    }

    private static IEnumerable<(Type Type, MethodInfo Method)> Actions() =>
        typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && Group2Controllers.Contains(type.Name))
            .SelectMany(type => type
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
                .Select(method => (type, method)));
}
