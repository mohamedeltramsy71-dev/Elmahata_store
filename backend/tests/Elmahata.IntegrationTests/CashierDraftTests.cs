using System.Net;
using System.Net.Http.Json;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class CashierDraftTests : CatalogTestBase
{
    private const string Customers = "/api/v1/customers";
    private const string Sales = "/api/v1/sale-invoices";

    public CashierDraftTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Concurrent_local_and_international_phones_return_the_same_customer()
    {
        using var client = await OwnerClientAsync();
        var local = client.PostAsJsonAsync(Customers, new { FullName = "أحمد سمير", Phone = "01012345678" }, Token);
        var international = client.PostAsJsonAsync(Customers, new { FullName = "أحمد سمير", Phone = "+20 1012345678" }, Token);
        await Task.WhenAll(local, international);
        using var first = await local;
        using var second = await international;

        new[] { first.StatusCode, second.StatusCode }.ShouldBe(
            new[] { HttpStatusCode.OK, HttpStatusCode.Created }, ignoreOrder: true);
        int id = (await BodyAsync(first)).GetProperty("id").GetInt32();
        (await BodyAsync(second)).GetProperty("id").GetInt32().ShouldBe(id);

        using var byPhone = await client.GetAsync(Customers + "?phone=00201012345678", Token);
        byPhone.EnsureSuccessStatusCode();
        (await BodyAsync(byPhone)).GetProperty("totalCount").GetInt32().ShouldBe(1);

        using var byName = await client.GetAsync(Customers + "?search=" + Uri.EscapeDataString("احمد"), Token);
        byName.EnsureSuccessStatusCode();
        (await BodyAsync(byName)).GetProperty("items").EnumerateArray()
            .Single().GetProperty("id").GetInt32().ShouldBe(id);

        using var profile = await client.GetAsync($"{Customers}/{id}", Token);
        profile.EnsureSuccessStatusCode();
        (await BodyAsync(profile)).GetProperty("balance").GetDecimal().ShouldBe(0m);
    }

    [Fact]
    public async Task A_cashier_gets_only_their_branch_balance_in_the_shared_customer_profile()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int main = await context.Branches.Where(branch => branch.IsMain).Select(branch => branch.Id).SingleAsync(Token);
        var other = new Branch { Name = "Other branch" };
        var customer = new Customer
        {
            FullName = "Shared Customer", SearchName = "shared customer",
            Phone = "01012345678", NormalizedPhone = "+201012345678",
        };
        context.AddRange(other, customer);
        var cashier = await context.Users.SingleAsync(user => user.Id == staff.Id, Token);
        cashier.BranchId = main;
        await context.SaveChangesAsync(Token);

        context.CustomerBranchBalances.AddRange(
            new CustomerBranchBalance { BranchId = main, CustomerId = customer.Id, Balance = 10m },
            new CustomerBranchBalance { BranchId = other.Id, CustomerId = customer.Id, Balance = 40m });
        await context.SaveChangesAsync(Token);

        string path = $"{Customers}/{customer.Id}";
        using var cashierClient = ClientOf(cashier);
        using var cashierView = await cashierClient.GetAsync(path, Token);
        using var ownerView = await owner.GetAsync(path, Token);
        cashierView.EnsureSuccessStatusCode();
        ownerView.EnsureSuccessStatusCode();
        (await BodyAsync(cashierView)).GetProperty("balance").GetDecimal().ShouldBe(10m);
        (await BodyAsync(ownerView)).GetProperty("balance").GetDecimal().ShouldBe(50m);

        using var otherInvoices = await cashierClient.GetAsync(path + $"/invoices?branchId={other.Id}", Token);
        otherInvoices.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Alternate_barcode_and_name_find_the_same_variant_and_preview_is_read_only()
    {
        using var client = await OwnerClientAsync();
        var (branchId, variantId, _) = await AddItemAsync();
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Customers.Add(new Customer
        {
            FullName = "Cashier Customer", SearchName = "cashier customer",
            Phone = "01012345678", NormalizedPhone = "+201012345678",
        });
        await context.SaveChangesAsync(Token);
        int customerId = await context.Customers.Select(customer => customer.Id).SingleAsync(Token);

        using var first = await client.GetAsync(Sales + "/items/lookup?code=ABC-1", Token);
        using var second = await client.GetAsync(Sales + "/items/lookup?code=ABC-2", Token);
        first.EnsureSuccessStatusCode();
        second.EnsureSuccessStatusCode();
        (await BodyAsync(first)).GetProperty("item").GetProperty("variantId").GetInt32().ShouldBe(variantId);
        var item = (await BodyAsync(second)).GetProperty("item");
        item.GetProperty("variantId").GetInt32().ShouldBe(variantId);
        item.GetProperty("availableQuantity").GetInt32().ShouldBe(3);
        item.TryGetProperty("lastPurchaseCost", out _).ShouldBeFalse();

        using var search = await client.GetAsync(Sales + "/items?q=charge", Token);
        search.EnsureSuccessStatusCode();
        (await BodyAsync(search)).GetProperty("items").EnumerateArray()
            .Single().GetProperty("variantId").GetInt32().ShouldBe(variantId);

        using var preview = await client.PostAsJsonAsync(Sales + "/preview", new
        {
            BranchId = branchId, CustomerId = customerId, DiscountInput = 10m,
            Lines = new[] { new { VariantId = variantId, Quantity = 2 }, new { VariantId = variantId, Quantity = 2 } },
        }, Token);
        preview.EnsureSuccessStatusCode();
        var draft = await BodyAsync(preview);
        draft.GetProperty("total").GetDecimal().ShouldBe(390m);
        draft.GetProperty("lines").EnumerateArray()
            .ShouldAllBe(line => line.GetProperty("isStockShort").GetBoolean());

        var level = await context.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(Token);
        level.Quantity.ShouldBe(5);
        level.ReservedQuantity.ShouldBe(2);
        (await context.SaleInvoices.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await context.CustomerEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await context.CustomerBranchBalances.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task Serial_lookup_and_preview_only_use_pieces_on_the_selected_branch_shelf()
    {
        using var client = await OwnerClientAsync();
        var (branchId, variantId, unitId) = await AddItemAsync(serialTracked: true);
        long selectedId = unitId ?? throw new InvalidOperationException("Expected a serialized unit.");

        using var inGoods = await client.GetAsync(Sales + $"/items/lookup?branchId={branchId}&serial=PHONE-2", Token);
        inGoods.EnsureSuccessStatusCode();
        var match = await BodyAsync(inGoods);
        match.GetProperty("productUnitId").GetInt64().ShouldBe(selectedId);
        match.GetProperty("item").GetProperty("availableQuantity").GetInt32().ShouldBe(1);

        using var inStorage = await client.GetAsync(Sales + $"/items/lookup?branchId={branchId}&serial=IN-STORAGE", Token);
        inStorage.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var other = new Branch { Name = "Other" };
            context.Branches.Add(other);
            await context.SaveChangesAsync(Token);

            using var otherBranch = await client.GetAsync(Sales + $"/items/lookup?branchId={other.Id}&serial=PHONE-2", Token);
            otherBranch.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        var line = new { VariantId = variantId, Quantity = 1, ProductUnitIds = new[] { selectedId } };
        using var preview = await client.PostAsJsonAsync(Sales + "/preview", new
        {
            BranchId = branchId, Lines = new[] { line },
        }, Token);
        preview.EnsureSuccessStatusCode();
        (await BodyAsync(preview)).GetProperty("lines").EnumerateArray().Single()
            .GetProperty("requiresSerialSelection").GetBoolean().ShouldBeFalse();

        using var duplicate = await client.PostAsJsonAsync(Sales + "/preview", new
        {
            BranchId = branchId, Lines = new[] { line, line },
        }, Token);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private async Task<(int BranchId, int VariantId, long? UnitId)> AddItemAsync(bool serialTracked = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int branch = await context.Branches.Where(item => item.IsMain).Select(item => item.Id).SingleAsync(Token);
        var product = new Product { Name = "Charger", SearchText = "charger", IsSerialTracked = serialTracked };
        var variant = new ProductVariant
        {
            Product = product, DisplayName = "Charger", SearchText = "charger",
            SalePrice = 100m, MinSalePrice = 90m, IsDefault = true, LastPurchaseCost = 60m,
        };
        context.ProductVariants.Add(variant);
        await context.SaveChangesAsync(Token);

        context.ProductCodes.AddRange(
            new ProductCode { VariantId = variant.Id, Code = "ABC-1", CodeType = ProductCodeType.Barcode, IsPrimary = true },
            new ProductCode { VariantId = variant.Id, Code = "ABC-2", CodeType = ProductCodeType.Barcode });
        context.StockLevels.Add(new StockLevel
        {
            BranchId = branch, VariantId = variant.Id, Quantity = 5, ReservedQuantity = 2,
        });

        ProductUnit? unit = null;
        if (serialTracked)
        {
            unit = Piece(branch, variant.Id, "PHONE-1", StockLocation.Goods);
            unit.Serial2 = "PHONE-2";
            context.ProductUnits.AddRange(unit, Piece(branch, variant.Id, "IN-STORAGE", StockLocation.Storage));
        }

        await context.SaveChangesAsync(Token);
        return (branch, variant.Id, unit?.Id);
    }

    private static ProductUnit Piece(int branch, int variant, string serial, StockLocation location) => new()
    {
        BranchId = branch, VariantId = variant, Serial1 = serial, Location = location,
        Status = ProductUnitStatus.InStock, Condition = ProductUnitCondition.New, UnitCost = 60m,
    };
}
