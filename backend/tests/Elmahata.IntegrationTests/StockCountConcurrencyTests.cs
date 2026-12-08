using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Starting and cancelling counts while stock moves, each round in a branch of its own.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountConcurrencyTests : StockCountTestBase
{
    private const int Rounds = 15;
    private const int Sales = 10;

    public StockCountConcurrencyTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task A_start_beside_sales_gives_a_snapshot_that_no_sale_changes_afterwards()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            var variant = await AddVariantAsync($"Cover {round}");
            await StockAsync(branch, variant, goods: 20);
            var tasks = new List<Func<Task<object>>>
            {
                async () => await StartAsync(Full(branch)),
            };
            tasks.AddRange(Enumerable.Range(0, Sales).Select<int, Func<Task<object>>>(_ =>
                async () => await TryMoveAsync(Move(branch, StockMovementType.SaleOut, StockLocation.Goods, variant, 1))));

            var results = await RunTogetherAsync(tasks);

            var start = (Result<StockCountListItem>)results[0];
            start.IsSuccess.ShouldBeTrue(start.Error?.Message);
            var sales = results.Skip(1).Cast<Result<IReadOnlyList<StockMovementResult>>>().ToList();
            sales.Where(sale => sale.IsFailure).ShouldAllBe(sale => sale.Error!.Code == FrozenCode);
            var line = (await LinesAsync(start.Value.Id)).Single(item => item.VariantId == variant);
            (await GoodsAsync(variant, branch)).ShouldBe(line.SystemQuantity);
            line.SystemQuantity.ShouldBe(20 - sales.Count(sale => sale.IsSuccess));
        }
    }

    [Fact]
    public async Task Two_starts_of_the_same_place_give_one_open_count_and_one_refusal()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            await AddVariantAsync($"Cover {round}");

            var results = await RunTogetherAsync(new List<Func<Task<object>>>
            {
                async () => await StartAsync(Full(branch)),
                async () => await StartAsync(Full(branch)),
                async () => await StartAsync(Full(branch)),
            });

            var starts = results.Cast<Result<StockCountListItem>>().ToList();
            starts.Count(start => start.IsSuccess).ShouldBe(1);
            starts.Where(start => start.IsFailure).ShouldAllBe(start => start.Error!.Code == "count_already_open");
            var counts = await ReadAsync(context => context.StockCounts
                .IgnoreQueryFilters()
                .Where(count => count.BranchId == branch)
                .ToListAsync(Token));
            counts.ShouldHaveSingleItem().Number.ShouldBe("SC-000001");
        }
    }

    [Fact]
    public async Task Starts_in_different_places_run_side_by_side_with_their_own_numbers()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var first = await AddBranchAsync($"First {round}");
            var second = await AddBranchAsync($"Second {round}");
            var variant = await AddVariantAsync($"Cover {round}");
            await StockAsync(first, variant, goods: 5, storage: 5);
            await StockAsync(second, variant, goods: 5, storage: 5);

            var results = await RunTogetherAsync(new List<Func<Task<object>>>
            {
                async () => await StartAsync(Full(first)),
                async () => await StartAsync(Full(first, StockLocation.Storage)),
                async () => await StartAsync(Full(second)),
                async () => await StartAsync(Full(second, StockLocation.Storage)),
            });

            var starts = results.Cast<Result<StockCountListItem>>().ToList();
            starts.ShouldAllBe(start => start.IsSuccess);
            starts.Where(start => start.Value.BranchId == first).Select(start => start.Value.Number).Order()
                .ShouldBe(new[] { "SC-000001", "SC-000002" });
            starts.Where(start => start.Value.BranchId == second).Select(start => start.Value.Number).Order()
                .ShouldBe(new[] { "SC-000001", "SC-000002" });
        }
    }

    [Fact]
    public async Task Two_cancels_of_the_same_count_give_one_cancel_and_one_refusal()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            var variant = await AddVariantAsync($"Cover {round}");
            await StockAsync(branch, variant, goods: 5);
            var started = await StartOkAsync(Full(branch));

            var results = await RunTogetherAsync(new List<Func<Task<object>>>
            {
                async () => await CancelAsync(started.Id),
                async () => await CancelAsync(started.Id),
                async () => await CancelAsync(started.Id),
            });

            var cancels = results.Cast<Result<StockCountListItem>>().ToList();
            cancels.Count(cancel => cancel.IsSuccess).ShouldBe(1);
            cancels.Where(cancel => cancel.IsFailure).ShouldAllBe(cancel => cancel.Error!.Code == "count_not_open");
            (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Cancelled);
        }
    }

    [Fact]
    public async Task A_cancel_beside_sales_loses_no_sale_and_no_quantity()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            var variant = await AddVariantAsync($"Cover {round}");
            await StockAsync(branch, variant, goods: 20);
            var started = await StartOkAsync(Full(branch));
            var tasks = new List<Func<Task<object>>>
            {
                async () => await CancelAsync(started.Id),
            };
            tasks.AddRange(Enumerable.Range(0, Sales).Select<int, Func<Task<object>>>(_ =>
                async () => await TryMoveAsync(Move(branch, StockMovementType.SaleOut, StockLocation.Goods, variant, 1))));

            var results = await RunTogetherAsync(tasks);

            ((Result<StockCountListItem>)results[0]).IsSuccess.ShouldBeTrue();
            var sales = results.Skip(1).Cast<Result<IReadOnlyList<StockMovementResult>>>().ToList();
            sales.Where(sale => sale.IsFailure).ShouldAllBe(sale => sale.Error!.Code == FrozenCode);
            (await GoodsAsync(variant, branch)).ShouldBe(20 - sales.Count(sale => sale.IsSuccess));
            (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Cancelled);

            // Once the count has ended nothing is frozen.
            (await TryMoveAsync(Move(branch, StockMovementType.SaleOut, StockLocation.Goods, variant, 1)))
                .IsSuccess.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task A_start_beside_transfers_in_opposite_orders_does_not_deadlock()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            var first = await AddVariantAsync($"First {round}");
            var second = await AddVariantAsync($"Second {round}");
            await StockAsync(branch, first, goods: 30, storage: 30);
            await StockAsync(branch, second, goods: 30, storage: 30);
            var tasks = new List<Func<Task<object>>>
            {
                async () => await StartAsync(Full(branch)),
            };

            for (var index = 0; index < Sales; index++)
            {
                var forward = index % 2 == 0;
                tasks.Add(async () => await TryTransferAsync(
                    branch,
                    StockLocation.Goods,
                    StockLocation.Storage,
                    forward
                        ? new[] { new StockLine(first, 1), new StockLine(second, 1) }
                        : new[] { new StockLine(second, 1), new StockLine(first, 1) }));
            }

            var results = await RunTogetherAsync(tasks);

            var start = (Result<StockCountListItem>)results[0];
            start.IsSuccess.ShouldBeTrue(start.Error?.Message);
            var lines = await LinesAsync(start.Value.Id);
            lines.Single(line => line.VariantId == first).SystemQuantity.ShouldBe(await GoodsAsync(first, branch));
            lines.Single(line => line.VariantId == second).SystemQuantity.ShouldBe(await GoodsAsync(second, branch));
        }
    }

    // Starts every action at once, and fails the test on any exception, such as a deadlock.
    private static async Task<List<object>> RunTogetherAsync(List<Func<Task<object>>> actions)
    {
        var gate = new TaskCompletionSource();
        var tasks = actions
            .Select(action => Task.Run(
                async () =>
                {
                    await gate.Task;

                    return await action();
                },
                Token))
            .ToList();

        gate.SetResult();

        return [.. await Task.WhenAll(tasks)];
    }
}
