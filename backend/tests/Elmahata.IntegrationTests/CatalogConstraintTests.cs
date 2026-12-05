using Elmahata.Application.Abstractions;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The rules of the catalog and stock tables that the database itself keeps.</summary>
[Collection(DatabaseTestGroup.Name)]
public class CatalogConstraintTests : DatabaseTest
{
    public CatalogConstraintTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Code_is_never_used_again_even_when_inactive()
    {
        var variant = await AddVariantAsync();
        await SaveAsync(new ProductCode { VariantId = variant.Id, Code = "123", CodeType = ProductCodeType.Barcode, IsActive = false });
        var other = await AddVariantAsync();

        await ShouldBeRefusedAsync(
            new ProductCode { VariantId = other.Id, Code = "123", CodeType = ProductCodeType.Barcode },
            "IX_ProductCodes_Code");
    }

    [Fact]
    public async Task Two_brands_cannot_share_a_name()
    {
        await SaveAsync(new Brand { Name = "Anker" });

        await ShouldBeRefusedAsync(new Brand { Name = "Anker" }, "IX_Brands_Name");
    }

    [Fact]
    public async Task Name_of_a_deleted_brand_can_be_used_again()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SaveAsync(new Brand { Name = "Anker" });

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            context.Brands.Remove(await context.Brands.SingleAsync(cancellationToken));
            await context.SaveChangesAsync(cancellationToken);
        }

        await Should.NotThrowAsync(() => SaveAsync(new Brand { Name = "Anker" }));
    }

    [Fact]
    public async Task Two_root_categories_cannot_share_a_name()
    {
        await SaveAsync(new Category { Name = "Phones", Path = "/1/" });

        await ShouldBeRefusedAsync(
            new Category { Name = "Phones", Path = "/2/" },
            "IX_Categories_ParentId_Name");
    }

    [Fact]
    public async Task Product_has_one_default_variant()
    {
        var variant = await AddVariantAsync();
        var second = Variant();
        second.ProductId = variant.ProductId;
        second.AttributesKey = "1=1";

        await ShouldBeRefusedAsync(second, "IX_ProductVariants_ProductId");
    }

    [Fact]
    public async Task Lowest_price_cannot_be_above_the_sale_price()
    {
        var variant = Variant();
        variant.Product = new Product { Name = "Cover" };
        variant.MinSalePrice = variant.SalePrice + 1;

        await ShouldBeRefusedAsync(variant, "CK_ProductVariants_MinSalePrice");
    }

    [Fact]
    public async Task More_than_the_quantity_cannot_be_reserved()
    {
        var level = await StockLevelAsync(quantity: 2, reserved: 3);

        await ShouldBeRefusedAsync(level, "CK_StockLevels_ReservedWithinQuantity");
    }

    [Fact]
    public async Task Quantity_may_be_negative_when_nothing_is_reserved()
    {
        var level = await StockLevelAsync(quantity: -2, reserved: 0);

        await Should.NotThrowAsync(() => SaveAsync(level));
    }

    private static ProductVariant Variant() =>
        new() { DisplayName = "Cover", IsDefault = true, SalePrice = 100m, MinSalePrice = 90m };

    private async Task<ProductVariant> AddVariantAsync()
    {
        var variant = Variant();
        variant.Product = new Product { Name = "Cover" };
        await SaveAsync(variant);

        return variant;
    }

    private async Task<StockLevel> StockLevelAsync(int quantity, int reserved)
    {
        var variant = await AddVariantAsync();
        var branch = new Branch { Name = "A" };
        await SaveAsync(branch);

        return new StockLevel
        {
            VariantId = variant.Id,
            BranchId = branch.Id,
            Quantity = quantity,
            ReservedQuantity = reserved,
        };
    }

    private async Task SaveAsync<TEntity>(TEntity entity)
        where TEntity : class
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Add(entity);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task ShouldBeRefusedAsync<TEntity>(TEntity entity, string rule)
        where TEntity : class
    {
        var exception = await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(entity));

        exception.InnerException.ShouldNotBeNull().Message.ShouldContain(rule);
    }
}
