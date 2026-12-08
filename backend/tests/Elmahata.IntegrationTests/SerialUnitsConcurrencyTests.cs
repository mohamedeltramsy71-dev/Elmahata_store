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
/// Pieces registered and moved at the same moment, each operation in its own scope, connection
/// and transaction. A deadlock or a lock timeout is not accepted anywhere: the ordered locks must
/// make every operation wait its turn. After each round the numbers, the quantities and the ledger
/// must still agree with each other.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public class SerialUnitsConcurrencyTests : DatabaseTest
{
    private const int Rounds = 20;
    private const int Parallel = 10;

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    public SerialUnitsConcurrencyTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_same_number_registered_at_the_same_time_makes_one_piece()
    {
        var (branch, variants) = await SeedAsync(Rounds);

        for (var round = 0; round < Rounds; round++)
        {
            var variant = variants[round];
            var imei = Imei(round);

            var results = await TogetherAsync(
                Parallel,
                (_, services) => RegisterAsync(services, branch, Entry(variant, imei, 10m)));

            results.Count(result => result.IsSuccess).ShouldBe(1);
            results.Where(result => result.IsFailure)
                .ShouldAllBe(result => result.Error!.Code == "duplicate_serial");
            (await UnitsAsync(variant)).ShouldHaveSingleItem().Serial1.ShouldBe(imei);
            (await GoodsAsync(branch, variant)).ShouldBe(1);
            (await MovementsAsync(variant)).ShouldHaveSingleItem();
            await AssertSoundAsync(branch, variant);
        }

        await AssertNumbersAreUniqueAsync();
    }

    [Fact]
    public async Task Different_numbers_registered_at_the_same_time_all_count()
    {
        var (branch, variants) = await SeedAsync(Rounds);

        for (var round = 0; round < Rounds; round++)
        {
            var variant = variants[round];

            var results = await TogetherAsync(
                Parallel,
                (index, services) => RegisterAsync(
                    services,
                    branch,
                    Entry(variant, Imei((round * 100) + index), 10m + index)));

            results.ShouldAllBe(result => result.IsSuccess);

            // Each one saw the quantity the one before it left, so the numbers are 1 to 10.
            var movements = await MovementsAsync(variant);
            movements.Select(movement => movement.QuantityAfter).Order().ShouldBe(Enumerable.Range(1, Parallel));
            (await UnitsAsync(variant)).Count.ShouldBe(Parallel);
            (await GoodsAsync(branch, variant)).ShouldBe(Parallel);
            (await BranchCostAsync(branch, variant)).ShouldBe(14.5m, 0.001m);
            (await CompanyCostAsync(variant)).ShouldBe(14.5m, 0.001m);
            await AssertSoundAsync(branch, variant);
        }

        await AssertNumbersAreUniqueAsync();
    }

    [Fact]
    public async Task One_piece_moved_by_many_at_the_same_time_moves_once()
    {
        var (branch, variants) = await SeedAsync(Rounds);
        Factory.CurrentUser.HasAllBranchAccess = true;

        for (var round = 0; round < Rounds; round++)
        {
            var variant = variants[round];
            await RegisterOkAsync(branch, variant, Imei(round * 10), Imei((round * 10) + 1), Imei((round * 10) + 2));
            var id = (await UnitsAsync(variant)).First().Id;

            var results = await TogetherAsync(
                Parallel,
                (_, services) => MoveAsync(services, id, StockLocation.Storage));

            results.Count(result => result.IsSuccess).ShouldBe(1);
            results.Where(result => result.IsFailure)
                .ShouldAllBe(result => result.Error == StockErrors.SameLocation);
            (await UnitsAsync(variant)).Single(unit => unit.Id == id).Location.ShouldBe(StockLocation.Storage);
            (await GoodsAsync(branch, variant)).ShouldBe(2);
            (await StorageAsync(branch, variant)).ShouldBe(1);
            (await MovementsAsync(variant)).Count(line => line.Type == StockMovementType.TransferOut).ShouldBe(1);
            await AssertSoundAsync(branch, variant);
        }
    }

    [Fact]
    public async Task Pieces_whose_numbers_overlap_never_both_get_saved()
    {
        var (branch, variants) = await SeedAsync(Rounds);

        for (var round = 0; round < Rounds; round++)
        {
            var variant = variants[round];
            var a = Imei((round * 10) + 1);
            var b = Imei((round * 10) + 2);

            // Half of them hold a as the first and b as the second number. The other half hold
            // b as the first number, which is where the second number of the others is.
            var results = await TogetherAsync(
                Parallel,
                (index, services) => RegisterAsync(
                    services,
                    branch,
                    index % 2 == 0
                        ? Entry(variant, a, 10m, b)
                        : Entry(variant, b, 10m)));

            results.Count(result => result.IsSuccess).ShouldBe(1);
            results.Where(result => result.IsFailure)
                .ShouldAllBe(result => result.Error!.Code == "duplicate_serial");
            (await UnitsAsync(variant)).ShouldHaveSingleItem();
            (await GoodsAsync(branch, variant)).ShouldBe(1);
            await AssertSoundAsync(branch, variant);
        }

        await AssertNumbersAreUniqueAsync();
    }

    [Fact]
    public async Task Registering_and_moving_the_same_variant_at_the_same_time_stays_consistent()
    {
        var (branch, variants) = await SeedAsync(Rounds);
        Factory.CurrentUser.HasAllBranchAccess = true;

        for (var round = 0; round < Rounds; round++)
        {
            var variant = variants[round];
            await RegisterOkAsync(branch, variant, Imei(round * 100), Imei((round * 100) + 1));
            var existing = await UnitsAsync(variant);
            var first = existing[0].Id;
            var second = existing[1].Id;

            // Ten requests: three move the first piece, two the second, and five register new ones.
            var outcomes = await TogetherAsync(
                Parallel,
                async (index, services) =>
                {
                    if (index < 3)
                    {
                        return new Outcome("move", await MoveAsync(services, first, StockLocation.Storage));
                    }

                    if (index < 5)
                    {
                        return new Outcome("move", await MoveAsync(services, second, StockLocation.Storage));
                    }

                    return new Outcome("register", await RegisterAsync(
                        services,
                        branch,
                        Entry(variant, Imei((round * 100) + 10 + index), 10m)));
                });

            outcomes.Where(outcome => outcome.Kind == "register").ShouldAllBe(outcome => outcome.Result.IsSuccess);
            outcomes.Where(outcome => outcome.Kind == "move").Count(outcome => outcome.Result.IsSuccess).ShouldBe(2);
            (await UnitsAsync(variant)).Count.ShouldBe(7);
            (await GoodsAsync(branch, variant)).ShouldBe(5);
            (await StorageAsync(branch, variant)).ShouldBe(2);
            await AssertSoundAsync(branch, variant);
        }

        await AssertNumbersAreUniqueAsync();
    }

    [Fact]
    public async Task A_sold_piece_registered_again_by_many_comes_back_once()
    {
        var (branch, variants) = await SeedAsync(Rounds);

        for (var round = 0; round < Rounds; round++)
        {
            var variant = variants[round];
            var imei = Imei(round);
            await RegisterOkAsync(branch, variant, imei, Imei(round + 1000));
            var id = (await UnitsAsync(variant)).Single(unit => unit.Serial1 == imei).Id;
            await SellAsync(branch, id);
            (await GoodsAsync(branch, variant)).ShouldBe(1);

            var results = await TogetherAsync(
                Parallel,
                (_, services) => RegisterAsync(services, branch, Entry(variant, imei, 5m)));

            results.Count(result => result.IsSuccess).ShouldBe(1);
            results.Single(result => result.IsSuccess).Value.Single().Reused.ShouldBeTrue();
            results.Where(result => result.IsFailure)
                .ShouldAllBe(result => result.Error!.Code == "duplicate_serial");
            var units = await UnitsAsync(variant);
            units.Count.ShouldBe(2);
            units.Single(unit => unit.Id == id).Status.ShouldBe(ProductUnitStatus.InStock);
            (await GoodsAsync(branch, variant)).ShouldBe(2);
            await AssertSoundAsync(branch, variant);
        }

        await AssertNumbersAreUniqueAsync();
    }

    // The ledger, the quantities and the pieces must tell the same story.
    private async Task AssertSoundAsync(int branch, int variant)
    {
        var units = await UnitsAsync(variant);
        var movements = await MovementsAsync(variant);
        var inGoods = units.Count(unit => unit.Status == ProductUnitStatus.InStock && unit.Location == StockLocation.Goods);
        var inStorage = units.Count(unit => unit.Status == ProductUnitStatus.InStock && unit.Location == StockLocation.Storage);

        (await GoodsAsync(branch, variant)).ShouldBe(inGoods);
        (await StorageAsync(branch, variant)).ShouldBe(inStorage);

        foreach (var unit in units)
        {
            var own = movements.Where(movement => movement.ProductUnitId == unit.Id).OrderBy(movement => movement.Id).ToList();

            own.ShouldNotBeEmpty();
            own[0].Type.ShouldBeOneOf(StockMovementType.PurchaseIn, StockMovementType.OpeningBalance);
            own.Count(movement => movement.Type == StockMovementType.TransferOut)
                .ShouldBe(own.Count(movement => movement.Type == StockMovementType.TransferIn));

            foreach (var group in own.Where(movement => movement.TransferGroupId is not null).GroupBy(movement => movement.TransferGroupId))
            {
                group.Count().ShouldBe(2);
                group.Select(movement => movement.Type).Order()
                    .ShouldBe(new[] { StockMovementType.TransferIn, StockMovementType.TransferOut });
            }

            if (unit.Status == ProductUnitStatus.InStock)
            {
                own[^1].Location.ShouldBe(unit.Location);
                own[^1].Type.ShouldBeOneOf(
                    StockMovementType.PurchaseIn,
                    StockMovementType.OpeningBalance,
                    StockMovementType.TransferIn);
            }
        }

        // No ledger line of a piece is left without the quantity that it changed.
        movements.ShouldAllBe(movement => movement.QuantityChange != 0);
    }

    private async Task AssertNumbersAreUniqueAsync()
    {
        var units = await ReadAsync(context => context.ProductUnits.IgnoreQueryFilters().AsNoTracking().ToListAsync(Token));
        var numbers = units
            .SelectMany(unit => new[] { unit.Serial1, unit.Serial2 })
            .Where(number => number is not null)
            .Select(number => number!)
            .ToList();

        numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count().ShouldBe(numbers.Count);
    }

    private static UnitEntry Entry(int variant, string serial1, decimal cost, string? serial2 = null) =>
        new(variant, serial1, serial2, ProductUnitCondition.New, cost);

    private static Task<Result<IReadOnlyList<RegisteredUnit>>> RegisterAsync(
        IServiceProvider services,
        int branch,
        params UnitEntry[] units) =>
        services.GetRequiredService<IProductUnitService>().RegisterAsync(
            new RegisterUnitsRequest(branch, StockMovementType.PurchaseIn, StockLocation.Goods, units),
            Token);

    private static Task<Result<RegisteredUnit>> MoveAsync(IServiceProvider services, long id, StockLocation to) =>
        services.GetRequiredService<ProductUnitOperationService>().MoveAsync(id, new MoveUnitRequest { To = to }, Token);

    private async Task RegisterOkAsync(int branch, int variant, params string[] imeis)
    {
        var results = await TogetherAsync(
            1,
            (_, services) => RegisterAsync(services, branch, [.. imeis.Select(imei => Entry(variant, imei, 10m))]));

        results.Single().IsSuccess.ShouldBeTrue(results.Single().Error?.Message);
    }

    // Takes the piece out the way a sale will.
    private async Task SellAsync(int branch, long id)
    {
        var results = await TogetherAsync(
            1,
            async (_, services) =>
            {
                var context = services.GetRequiredService<AppDbContext>();
                var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(item => item.Id == id, Token);
                var moved = await services.GetRequiredService<IStockService>().MoveAsync(
                    new StockMoveRequest(
                        branch,
                        StockMovementType.SaleOut,
                        unit.Location,
                        [new StockLine(unit.VariantId, 1) { Unit = unit }]),
                    Token);

                if (moved.IsSuccess)
                {
                    unit.Status = ProductUnitStatus.Sold;
                    unit.SaleLineId = 5;
                    unit.SoldAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
                    await context.SaveChangesAsync(Token);
                }

                return Result.Success();
            });

        results.ShouldHaveSingleItem();
    }

    // All start together, then every one of them is waited for. An exception fails the test.
    private async Task<List<T>> TogetherAsync<T>(int count, Func<int, IServiceProvider, Task<T>> action)
        where T : notnull
    {
        var start = new TaskCompletionSource();
        var tasks = Enumerable.Range(0, count)
            .Select(index => Task.Run(
                async () =>
                {
                    await start.Task;
                    await using var scope = CreateScope();
                    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    await using var transaction = await context.Database.BeginTransactionAsync(Token);
                    var result = await action(index, scope.ServiceProvider);

                    if (Succeeded(result))
                    {
                        await transaction.CommitAsync(Token);
                    }

                    return result;
                },
                Token))
            .ToList();

        await Task.Delay(200, Token);
        start.SetResult();

        return [.. await Task.WhenAll(tasks).WaitAsync(Limit, Token)];
    }

    // Commits only what succeeded, as a caller would.
    private static bool Succeeded<T>(T result) => result switch
    {
        Result single => single.IsSuccess,
        Outcome outcome => outcome.Result.IsSuccess,
        _ => false,
    };

    private sealed record Outcome(string Kind, Result Result);

    private async Task<(int Branch, List<int> Variants)> SeedAsync(int variantCount)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Serial concurrent branch" };
        var products = new List<Product>();

        for (var index = 0; index < variantCount; index++)
        {
            var name = $"Phone {index}";
            var product = new Product { Name = name, SearchText = name.ToLowerInvariant(), IsSerialTracked = true };
            product.Variants.Add(new ProductVariant
            {
                AttributesKey = string.Empty,
                DisplayName = name,
                SearchText = name.ToLowerInvariant(),
                IsDefault = true,
                SalePrice = 1000m,
                MinSalePrice = 900m,
            });
            products.Add(product);
        }

        context.Branches.Add(branch);
        context.Products.AddRange(products);
        await context.SaveChangesAsync(Token);

        return (branch.Id, [.. products.Select(product => product.Variants.Single().Id)]);
    }

    // A valid IMEI of 15 digits made from a number.
    private static string Imei(int number)
    {
        var body = $"35{number:D12}";

        for (var check = 0; check < 10; check++)
        {
            var candidate = body + check;

            if (PassesLuhn(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("No check digit fits.");
    }

    private static bool PassesLuhn(string digits)
    {
        var sum = 0;

        for (var position = 0; position < digits.Length; position++)
        {
            var digit = digits[digits.Length - 1 - position] - '0';

            if (position % 2 == 1)
            {
                digit *= 2;

                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }

    private async Task<List<ProductUnit>> UnitsAsync(int variant) =>
        await ReadAsync(context => context.ProductUnits
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(unit => unit.VariantId == variant)
            .OrderBy(unit => unit.Id)
            .ToListAsync(Token));

    private async Task<List<StockMovement>> MovementsAsync(int variant) =>
        await ReadAsync(context => context.StockMovements
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(movement => movement.VariantId == variant)
            .OrderBy(movement => movement.Id)
            .ToListAsync(Token));

    private async Task<int> GoodsAsync(int branch, int variant) =>
        await ReadAsync(context => context.StockLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branch && level.VariantId == variant)
            .Select(level => level.Quantity)
            .SingleOrDefaultAsync(Token));

    private async Task<int> StorageAsync(int branch, int variant) =>
        await ReadAsync(context => context.StorageLevels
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

    private async Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
