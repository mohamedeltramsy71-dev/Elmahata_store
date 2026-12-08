using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Posting, entering, cancelling and selling at the same moment, each round in a branch of its own.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountPostingConcurrencyTests : StockCountTestBase
{
    private const int Rounds = 10;
    private const int Variants = 5;

    public StockCountPostingConcurrencyTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Edits_beside_a_post_end_up_as_the_stock_and_never_apart_from_it()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var (branch, variants, started) = await CountedAsync(round, counted: 8);
            var tasks = new List<Func<Task<object>>> { async () => await PostCountAsync(started.Id) };
            tasks.AddRange(variants.Select<int, Func<Task<object>>>(variant =>
                async () => await EnterAsync(started.Id, Line(variant, 6, "edit"))));

            var results = await RunTogetherAsync(tasks);

            var post = (Result<StockCountPostResult>)results[0];
            post.IsSuccess.ShouldBeTrue($"{post.Error?.Code}: {post.Error?.Message}");
            results.Skip(1).Cast<Result<StockCountLinesResult>>()
                .Where(edit => edit.IsFailure).ShouldAllBe(edit => edit.Error!.Code == "count_not_open");
            var lines = await LinesAsync(started.Id);

            foreach (var variant in variants)
            {
                (await GoodsAsync(variant, branch)).ShouldBe(lines.Single(line => line.VariantId == variant).CountedQuantity!.Value);
            }

            (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Posted);
        }
    }

    [Fact]
    public async Task Two_posts_of_the_same_count_post_it_once()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var (branch, variants, started) = await CountedAsync(round, counted: 7);

            var results = await RunTogetherAsync(new List<Func<Task<object>>>
            {
                async () => await PostCountAsync(started.Id),
                async () => await PostCountAsync(started.Id),
                async () => await PostCountAsync(started.Id),
            });

            var posts = results.Cast<Result<StockCountPostResult>>().ToList();
            posts.Count(post => post.IsSuccess).ShouldBe(1, string.Join(" | ", posts.Select(post => $"{post.Error?.Code}: {post.Error?.Message}")));
            posts.Where(post => post.IsFailure).ShouldAllBe(post => post.Error!.Code == "count_not_open");

            foreach (var variant in variants)
            {
                (await GoodsAsync(variant, branch)).ShouldBe(7);
                (await MovementsAsync(variant, StockMovementType.StocktakeOut)).Count.ShouldBe(1);
            }
        }
    }

    [Fact]
    public async Task A_post_beside_a_cancel_gives_one_outcome_and_a_consistent_stock()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var (branch, variants, started) = await CountedAsync(round, counted: 7);

            var results = await RunTogetherAsync(new List<Func<Task<object>>>
            {
                async () => await PostCountAsync(started.Id),
                async () => await CancelAsync(started.Id),
            });

            var post = (Result<StockCountPostResult>)results[0];
            var cancel = (Result<StockCountListItem>)results[1];
            (post.IsSuccess ^ cancel.IsSuccess).ShouldBeTrue();
            var expected = post.IsSuccess ? 7 : 10;
            (await CountAsync(started.Id)).Status.ShouldBe(post.IsSuccess ? StockCountStatus.Posted : StockCountStatus.Cancelled);

            foreach (var variant in variants)
            {
                (await GoodsAsync(variant, branch)).ShouldBe(expected);
            }
        }
    }

    [Fact]
    public async Task Sales_beside_a_post_are_refused_until_it_ends_and_none_is_lost()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var (branch, variants, started) = await CountedAsync(round, counted: 7);
            var variant = variants[0];
            var tasks = new List<Func<Task<object>>> { async () => await PostCountAsync(started.Id) };
            tasks.AddRange(Enumerable.Range(0, 8).Select<int, Func<Task<object>>>(_ =>
                async () => await TryMoveAsync(Move(branch, StockMovementType.SaleOut, StockLocation.Goods, variant, 1))));

            var results = await RunTogetherAsync(tasks);

            var post = (Result<StockCountPostResult>)results[0];
            post.IsSuccess.ShouldBeTrue($"{post.Error?.Code}: {post.Error?.Message}");
            var sales = results.Skip(1).Cast<Result<IReadOnlyList<StockMovementResult>>>().ToList();
            // The sales after the post meet the real stock, which can run out.
            sales.Where(sale => sale.IsFailure).ShouldAllBe(sale => sale.Error!.Code == FrozenCode || sale.Error!.Code == "insufficient_stock");
            (await GoodsAsync(variant, branch)).ShouldBe(7 - sales.Count(sale => sale.IsSuccess));
        }
    }

    [Fact]
    public async Task Edits_of_the_same_line_at_the_same_moment_leave_one_of_them()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            var variant = await AddVariantAsync($"Cover {round}");
            await StockAsync(branch, variant, goods: 10);
            var started = await StartOkAsync(Full(branch));
            var tasks = Enumerable.Range(1, 6).Select<int, Func<Task<object>>>(quantity =>
                async () => await EnterAsync(started.Id, Line(variant, quantity, $"edit {quantity}"))).ToList();

            var results = await RunTogetherAsync(tasks);

            results.Cast<Result<StockCountLinesResult>>().ShouldAllBe(edit => edit.IsSuccess);
            var line = (await LinesAsync(started.Id)).Single(item => item.VariantId == variant);
            line.CountedQuantity.ShouldNotBeNull();
            line.Reason.ShouldBe($"edit {line.CountedQuantity}");
        }
    }

    [Fact]
    public async Task Scans_of_the_same_pieces_at_the_same_moment_leave_one_consistent_set()
    {
        await PrepareAsync();

        for (var round = 0; round < Rounds; round++)
        {
            var branch = await AddBranchAsync($"Round {round}");
            var phone = await AddVariantAsync($"Phone {round}", serialTracked: true);
            string[] serials = [$"R{round}-1", $"R{round}-2", $"R{round}-3"];
            await RegisterUnitsAsync(branch, phone, StockLocation.Goods, serials);
            var started = await StartOkAsync(Full(branch));
            var sets = new[] { serials[..1], serials[..2], serials, serials[1..] };

            var results = await RunTogetherAsync(sets.Select<string[], Func<Task<object>>>(set =>
                async () => await EnterAsync(started.Id, Scan(phone, "scan", set))).ToList());

            results.Cast<Result<StockCountLinesResult>>().ShouldAllBe(edit => edit.IsSuccess);
            var line = (await LinesAsync(started.Id)).Single(item => item.VariantId == phone);
            var scanned = await ReadAsync(context => context.StockCountUnits
                .Where(scan => scan.StockCountLineId == line.Id)
                .CountAsync(Token));
            scanned.ShouldBe(line.CountedQuantity!.Value);
        }
    }

    private async Task<(int Branch, List<int> Variants, StockCountListItem Started)> CountedAsync(int round, int counted)
    {
        var branch = await AddBranchAsync($"Round {round}");
        var variants = new List<int>();

        for (var index = 0; index < Variants; index++)
        {
            var variant = await AddVariantAsync($"Cover {round}-{index}");
            await StockAsync(branch, variant, goods: 10);
            variants.Add(variant);
        }

        var started = await StartOkAsync(Full(branch));

        // The count also holds the other variants of the catalog, which are counted as the system has them.
        var entries = (await LinesAsync(started.Id))
            .Select(line => variants.Contains(line.VariantId)
                ? Line(line.VariantId, counted, "count")
                : Line(line.VariantId, line.SystemQuantity))
            .ToArray();
        await EnterOkAsync(started.Id, entries);

        return (branch, variants, started);
    }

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
