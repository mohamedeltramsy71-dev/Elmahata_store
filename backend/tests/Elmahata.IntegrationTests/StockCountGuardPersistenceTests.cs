using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The guard of a closed count when only the line is loaded.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountGuardPersistenceTests : DatabaseTest
{
    public StockCountGuardPersistenceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Line_of_an_open_count_can_be_changed_without_loading_the_count()
    {
        await AddLineAsync(StockCountStatus.Counting);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var line = await ReadLineAsync(context);
        line.CountedQuantity = 3;

        await Should.NotThrowAsync(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Line_of_a_posted_count_is_refused_without_loading_the_count()
    {
        await AddLineAsync(StockCountStatus.Posted);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var line = await ReadLineAsync(context);
        line.CountedQuantity = 3;

        await Should.ThrowAsync<InvalidOperationException>(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public async Task Piece_of_a_cancelled_count_is_refused_when_nothing_is_loaded()
    {
        var lineId = await AddLineAsync(StockCountStatus.Cancelled);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Add(new StockCountUnit { StockCountLineId = lineId, ProductUnitId = 1 });

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("stock count");
    }

    private static Task<StockCountLine> ReadLineAsync(AppDbContext context) =>
        context.StockCountLines
            .IgnoreQueryFilters()
            .SingleAsync(TestContext.Current.CancellationToken);

    // A new count may be saved in any status, which gives the test a closed one.
    private async Task<long> AddLineAsync(StockCountStatus status)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "A" };
        var variant = new ProductVariant
        {
            Product = new Product { Name = "Cover" },
            DisplayName = "Cover",
            IsDefault = true,
        };
        context.AddRange(branch, variant);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var line = new StockCountLine { VariantId = variant.Id };
        var count = new StockCount
        {
            BranchId = branch.Id,
            Location = StockLocation.Goods,
            Number = "SC-000001",
            Scope = StockCountScope.Full,
            Status = status,
            StartedById = 1,
        };
        count.Lines.Add(line);
        context.Add(count);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return line.Id;
    }
}
