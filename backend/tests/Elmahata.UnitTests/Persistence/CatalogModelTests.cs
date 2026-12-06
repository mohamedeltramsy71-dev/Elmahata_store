using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.UnitTests.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

/// <summary>Checks the catalog and stock model. No database connection is opened.</summary>
public class CatalogModelTests
{
    [Fact]
    public void Every_soft_deletable_entity_is_filtered()
    {
        using var context = CreateContext();

        var softDeletable = GetModel(context)
            .GetEntityTypes()
            .Where(entity => typeof(ISoftDelete).IsAssignableFrom(entity.ClrType))
            .ToList();

        softDeletable.ShouldAllBe(entity => entity.GetQueryFilter() != null);
    }

    [Theory]
    [InlineData(typeof(StockCountLine))]
    [InlineData(typeof(StockCountUnit))]
    [InlineData(typeof(VariantCost))]
    [InlineData(typeof(ProductCode))]
    public void Children_without_a_branch_column_are_filtered(Type type)
    {
        using var context = CreateContext();

        GetModel(context).FindEntityType(type)!.GetQueryFilter().ShouldNotBeNull();
    }

    [Theory]
    [InlineData(typeof(Category), "[IsDeleted] = 0")]
    [InlineData(typeof(Brand), "[IsDeleted] = 0")]
    [InlineData(typeof(ProductVariant), "[IsDefault] = 1 AND [IsDeleted] = 0")]
    [InlineData(typeof(ProductCode), "[IsPrimary] = 1 AND [IsActive] = 1")]
    [InlineData(typeof(StockCount), "[Status] = 1")]
    public void Unique_rule_is_limited_to_the_rows_it_covers(Type type, string filter)
    {
        using var context = CreateContext();

        GetModel(context)
            .FindEntityType(type)!
            .GetIndexes()
            .ShouldContain(index => index.IsUnique && index.GetFilter() == filter);
    }

    [Fact]
    public void Product_code_is_unique_even_when_inactive()
    {
        using var context = CreateContext();

        var index = GetModel(context)
            .FindEntityType(typeof(ProductCode))!
            .GetIndexes()
            .Single(candidate => candidate.Properties.Single().Name == nameof(ProductCode.Code));

        index.IsUnique.ShouldBeTrue();
        index.GetFilter().ShouldBeNull();
    }

    [Theory]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.SalePrice), 2)]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.LastPurchaseCost), 4)]
    [InlineData(typeof(VariantBranchCost), nameof(VariantBranchCost.AverageCost), 4)]
    [InlineData(typeof(VariantCost), nameof(VariantCost.AverageCost), 4)]
    [InlineData(typeof(StockMovement), nameof(StockMovement.UnitCost), 4)]
    [InlineData(typeof(ProductUnit), nameof(ProductUnit.UnitCost), 4)]
    public void Prices_have_two_decimals_and_unit_costs_four(Type type, string property, int scale)
    {
        using var context = CreateContext();

        var column = GetModel(context).FindEntityType(type)!.FindProperty(property)!;

        column.GetPrecision().ShouldBe(18);
        column.GetScale().ShouldBe(scale);
    }

    private static IModel GetModel(AppDbContext context) =>
        context.GetService<IDesignTimeModel>().Model;

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options;

        return new AppDbContext(options, new FakeCurrentUser());
    }
}
