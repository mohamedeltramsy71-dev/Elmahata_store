using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>
/// Operations that really run at the same moment, each in its own scope, connection and
/// transaction. A deadlock or a lock timeout is not accepted anywhere: the ordered locks
/// must make every operation wait its turn instead.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public class StockConcurrencyTests : DatabaseTest
{
    private const int Rounds = 20;
    private const int Parallel = 10;

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    public StockConcurrencyTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_last_units_are_sold_once_however_many_try_at_the_same_time()
    {
        var (branches, variants) = await SeedAsync(1, Rounds);

        foreach (var variant in variants)
        {
            await OpenAsync(branches[0], variant, 5, 10m);

            var results = await TogetherAsync(
                Parallel,
                (_, service) => service.MoveAsync(Sale(branches[0], new StockLine(variant, 1)), Token));

            results.Count(result => result.IsSuccess).ShouldBe(5);
            results.Where(result => result.IsFailure)
                .ShouldAllBe(result => result.Error!.Code == "insufficient_stock");
            (await GoodsAsync(branches[0], variant)).ShouldBe(0);
            (await MovementsAsync(variant, StockMovementType.SaleOut)).Count.ShouldBe(5);
        }
    }

    [Fact]
    public async Task Purchases_at_the_same_time_add_up_and_average_the_cost()
    {
        var (branches, variants) = await SeedAsync(1, Rounds);

        foreach (var variant in variants)
        {
            var results = await TogetherAsync(
                Parallel,
                (index, service) => service.MoveAsync(
                    new StockMoveRequest(
                        branches[0],
                        StockMovementType.PurchaseIn,
                        StockLocation.Goods,
                        [new StockLine(variant, 1, 10m + index)]),
                    Token));

            results.ShouldAllBe(result => result.IsSuccess);

            // Each one saw the quantity the one before it left, so the numbers are 1 to 10.
            results.Select(result => result.Value.Single().QuantityAfter).Order()
                .ShouldBe(Enumerable.Range(1, Parallel));
            (await GoodsAsync(branches[0], variant)).ShouldBe(Parallel);
            (await BranchCostAsync(branches[0], variant)).ShouldBe(14.5m, 0.001m);
            (await CompanyCostAsync(variant)).ShouldBe(14.5m, 0.001m);
        }
    }

    [Fact]
    public async Task Lines_asked_in_opposite_orders_never_deadlock()
    {
        var (branches, variants) = await SeedAsync(1, Rounds * 2);

        for (var round = 0; round < Rounds; round++)
        {
            var first = variants[round * 2];
            var second = variants[(round * 2) + 1];
            await OpenAsync(branches[0], first, 100, 10m);
            await OpenAsync(branches[0], second, 100, 10m);

            var results = await TogetherAsync(
                Parallel,
                (index, service) => service.MoveAsync(
                    Sale(
                        branches[0],
                        index % 2 == 0
                            ? new[] { new StockLine(first, 1), new StockLine(second, 1) }
                            : new[] { new StockLine(second, 1), new StockLine(first, 1) }),
                    Token));

            results.ShouldAllBe(result => result.IsSuccess);
            (await GoodsAsync(branches[0], first)).ShouldBe(100 - Parallel);
            (await GoodsAsync(branches[0], second)).ShouldBe(100 - Parallel);
        }
    }

    [Fact]
    public async Task Purchases_in_two_branches_at_the_same_time_give_the_right_cost_of_the_company()
    {
        var (branches, variants) = await SeedAsync(2, Rounds);

        foreach (var variant in variants)
        {
            // Five in each branch, mixed, so that the two keep asking for the same company row.
            var results = await TogetherAsync(
                Parallel,
                (index, service) => service.MoveAsync(
                    index % 2 == 0
                        ? Purchase(branches[0], variant, 2, 10m)
                        : Purchase(branches[1], variant, 4, 20m),
                    Token));

            results.ShouldAllBe(result => result.IsSuccess);
            (await GoodsAsync(branches[0], variant)).ShouldBe(10);
            (await GoodsAsync(branches[1], variant)).ShouldBe(20);
            (await BranchCostAsync(branches[0], variant)).ShouldBe(10m, 0.001m);
            (await BranchCostAsync(branches[1], variant)).ShouldBe(20m, 0.001m);

            // (10 x 10 + 20 x 20) / 30
            (await CompanyCostAsync(variant)).ShouldBe(16.6667m, 0.001m);
        }
    }

    private static StockMoveRequest Sale(int branch, params StockLine[] lines) =>
        new(branch, StockMovementType.SaleOut, StockLocation.Goods, lines);

    private static StockMoveRequest Purchase(int branch, int variant, int quantity, decimal cost) =>
        new(branch, StockMovementType.PurchaseIn, StockLocation.Goods, [new StockLine(variant, quantity, cost)]);

    // All start together, then every one of them is waited for. An exception fails the test.
    private async Task<List<Result<IReadOnlyList<StockMovementResult>>>> TogetherAsync(
        int count,
        Func<int, IStockService, Task<Result<IReadOnlyList<StockMovementResult>>>> action)
    {
        var start = new TaskCompletionSource();
        var tasks = Enumerable.Range(0, count)
            .Select(index => Task.Run(
                async () =>
                {
                    await start.Task;

                    return await InTransactionAsync(service => action(index, service));
                },
                Token))
            .ToList();

        await Task.Delay(200, Token);
        start.SetResult();

        return [.. await Task.WhenAll(tasks).WaitAsync(Limit, Token)];
    }

    private async Task<Result<IReadOnlyList<StockMovementResult>>> InTransactionAsync(
        Func<IStockService, Task<Result<IReadOnlyList<StockMovementResult>>>> action)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await action(scope.ServiceProvider.GetRequiredService<IStockService>());

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    private async Task OpenAsync(int branch, int variant, int quantity, decimal cost)
    {
        var result = await InTransactionAsync(service => service.MoveAsync(
            new StockMoveRequest(
                branch,
                StockMovementType.OpeningBalance,
                StockLocation.Goods,
                [new StockLine(variant, quantity, cost)]),
            Token));

        result.IsSuccess.ShouldBeTrue();
    }

    private async Task<(List<int> Branches, List<int> Variants)> SeedAsync(int branchCount, int variantCount)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branches = Enumerable.Range(0, branchCount)
            .Select(index => new Branch { Name = $"Concurrent branch {index}" })
            .ToList();
        var products = new List<Product>();

        for (var index = 0; index < variantCount; index++)
        {
            var name = $"Product {index}";
            var product = new Product { Name = name, SearchText = name.ToLowerInvariant() };
            product.Variants.Add(new ProductVariant
            {
                AttributesKey = string.Empty,
                DisplayName = name,
                SearchText = name.ToLowerInvariant(),
                IsDefault = true,
                SalePrice = 10m,
                MinSalePrice = 5m,
            });
            products.Add(product);
        }

        context.Branches.AddRange(branches);
        context.Products.AddRange(products);
        await context.SaveChangesAsync(Token);

        return (
            [.. branches.Select(branch => branch.Id)],
            [.. products.Select(product => product.Variants.Single().Id)]);
    }

    private async Task<int> GoodsAsync(int branch, int variant) =>
        await ReadAsync(context => context.StockLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branch && level.VariantId == variant)
            .Select(level => level.Quantity)
            .SingleOrDefaultAsync(Token));

    private async Task<decimal> BranchCostAsync(int branch, int variant) =>
        await ReadAsync(context => context.VariantBranchCosts
            .IgnoreQueryFilters()
            .Where(cost => cost.BranchId == branch && cost.VariantId == variant)
            .Select(cost => cost.AverageCost)
            .SingleAsync(Token));

    private async Task<decimal> CompanyCostAsync(int variant) =>
        await ReadAsync(context => context.VariantCosts
            .IgnoreQueryFilters()
            .Where(cost => cost.VariantId == variant)
            .Select(cost => cost.AverageCost)
            .SingleAsync(Token));

    private async Task<List<StockMovement>> MovementsAsync(int variant, StockMovementType type) =>
        await ReadAsync(context => context.StockMovements
            .IgnoreQueryFilters()
            .Where(movement => movement.VariantId == variant && movement.Type == type)
            .ToListAsync(Token));

    private async Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
