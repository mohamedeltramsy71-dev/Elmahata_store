using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Suppliers;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class WebCatalogPublishingTests(ApiFactory factory) : AccessTest(factory)
{
    private const string AdminCategories = "/api/v1/web-admin/categories";
    private const string AdminProducts = "/api/v1/web-admin/products";
    private const string PublicProducts = "/api/v1/store/products";

    [Fact]
    public async Task Purchased_product_requires_explicit_publication_and_only_sellable_stock_counts()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (product, available, unavailable, unpurchased) = await ArrangeProductAsync();
        using var admin = Factory.CreateClient();
        using var shopper = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var category = await CreateCategoryAsync(admin, "phones");
        (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!.Items.ShouldBeEmpty();

        WebListingRequest Request(params int[] variants) => new()
        {
            CategoryId = category.Id, ProductId = product, Title = "Phone", Slug = "phone", VariantIds = variants,
        };

        using var rejected = await admin.PostAsJsonAsync(AdminProducts, Request(unpurchased), Token);
        rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var candidates = (await admin.GetFromJsonAsync<PagedResult<WebPublicationCandidate>>(AdminProducts + "/candidates", Token))!;
        candidates.Items.Single().Variants.Select(row => row.Id).ShouldBe(new[] { available, unavailable });
        using var draft = await admin.PostAsJsonAsync(AdminProducts, Request(available, unavailable), Token);
        draft.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listing = (await draft.Content.ReadFromJsonAsync<WebListingDetails>(Token))!;
        listing.PublishedAtUtc.ShouldBeNull();
        (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!.Items.ShouldBeEmpty();

        using var published = await admin.PostAsync(AdminProducts + $"/{listing.Id}/publish", null, Token);
        published.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var results = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!;
        var item = results.Items.Single();
        item.Variants.Select(row => row.Available).ShouldBe(new[] { true, false });

        using var hidden = await admin.DeleteAsync(AdminProducts + $"/{listing.Id}", Token);
        hidden.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Categories_reject_cycles_and_web_staff_cannot_write_in_another_branch()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var staff = await AddStaffAsync(UserType.WebStaff);
        await SetPermissionAsync(staff.Id, "WebCategories.View", PermissionEffect.Allow);
        var branch = await EnableStoreAsync();
        var other = await AddBranchAsync();
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var root = await CreateCategoryAsync(admin, "root");
        var child = await CreateCategoryAsync(admin, "child", root.Id);
        using var cycle = await admin.PutAsJsonAsync(AdminCategories + $"/{root.Id}", Category("root", child.Id), Token);
        cycle.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var foreign = await admin.PostAsJsonAsync(AdminCategories + $"?branchId={other}", Category("foreign", root.Id), Token);
        foreign.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await UseTokenAsync(admin, staff);
        using var denied = await admin.PostAsJsonAsync(AdminCategories, Category("denied"), Token);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await SetPermissionAsync(staff.Id, "WebCategories.Create", PermissionEffect.Allow);
        using var wrongBranch = await admin.PostAsJsonAsync(AdminCategories + $"?branchId={other}", Category("denied"), Token);
        wrongBranch.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var correctBranch = await admin.PostAsJsonAsync(AdminCategories + $"?branchId={branch}", Category("allowed"), Token);
        correctBranch.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<(int Product, int Available, int Unavailable, int Unpurchased)> ArrangeProductAsync()
    {
        var branch = await EnableStoreAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = new Product { Name = "Phone", SearchText = "PHONE" };
        var supplier = new Supplier { Kind = SupplierKind.Company, Name = "Supplier" };
        db.AddRange(product, supplier);
        await db.SaveChangesAsync(Token);
        var first = Variant(product.Id, "A");
        var second = Variant(product.Id, "B");
        var third = Variant(product.Id, "C");
        db.AddRange(first, second, third);
        await db.SaveChangesAsync(Token);

        var now = Factory.Clock.UtcNow;
        var invoice = new PurchaseInvoice
        {
            Number = "C1-01", BranchId = branch, SupplierId = supplier.Id, InvoiceDateUtc = now,
            Total = 40m, Status = PurchaseInvoiceStatus.Posted,
        };
        invoice.Lines.Add(Line(first.Id, StockLocation.Goods));
        invoice.Lines.Add(Line(second.Id, StockLocation.Storage));
        db.AddRange(invoice,
            new StockLevel { BranchId = branch, VariantId = first.Id, Quantity = 2, ReservedQuantity = 1, UpdatedAtUtc = now },
            new StockLevel { BranchId = branch, VariantId = second.Id, Quantity = 1, ReservedQuantity = 1, UpdatedAtUtc = now },
            new StorageLevel { BranchId = branch, VariantId = second.Id, Quantity = 2, UpdatedAtUtc = now },
            new StockLevel { BranchId = branch, VariantId = third.Id, Quantity = 5, UpdatedAtUtc = now });
        await db.SaveChangesAsync(Token);
        return (product.Id, first.Id, second.Id, third.Id);
    }

    private async Task<int> EnableStoreAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        db.WebStoreSettings.Add(new WebStoreSettings { BranchId = branch.Id, Enabled = true });
        await db.SaveChangesAsync(Token);
        return branch.Id;
    }

    private async Task<int> AddBranchAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Other catalog branch" };
        db.Branches.Add(branch);
        await db.SaveChangesAsync(Token);
        return branch.Id;
    }

    private async Task UseTokenAsync(HttpClient client, User user)
    {
        await using var scope = CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(user).Value);
    }

    private static async Task<WebCategoryDetails> CreateCategoryAsync(HttpClient client, string slug, long? parent = null)
    {
        using var response = await client.PostAsJsonAsync(AdminCategories, Category(slug, parent), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WebCategoryDetails>(Token))!;
    }

    private static WebCategoryRequest Category(string name, long? parent = null) =>
        new() { Name = name, Slug = name, ParentId = parent };

    private static ProductVariant Variant(int product, string label) => new()
    {
        ProductId = product, DisplayName = label, SearchText = label, AttributesKey = label, SalePrice = 20m, MinSalePrice = 10m,
    };

    private static PurchaseInvoiceLine Line(int variant, StockLocation location) => new()
    {
        VariantId = variant, Location = location, Quantity = 2, UnitCost = 10m, LineTotal = 20m,
    };
}
