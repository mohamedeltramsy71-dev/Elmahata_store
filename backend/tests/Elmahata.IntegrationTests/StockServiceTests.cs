using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Stock quantities, costs and the ledger on the real database.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockServiceTests : DatabaseTest
{
    private static readonly StockLocation Goods = StockLocation.Goods;
    private static readonly StockLocation Storage = StockLocation.Storage;

    public StockServiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stock_changes_need_a_transaction()
    {
        var (branch, variants) = await SeedAsync(1);
        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IStockService>();

        await Should.ThrowAsync<InvalidOperationException>(
            () => service.MoveAsync(Opening(branch, variants[0], 1, 1), Token));
        await Should.ThrowAsync<InvalidOperationException>(
            () => service.TransferAsync(new StockTransferRequest(branch, Goods, Storage, [new StockLine(variants[0], 1)]), Token));
        await Should.ThrowAsync<InvalidOperationException>(
            () => service.ReserveAsync(new StockReserveRequest(branch, [new StockLine(variants[0], 1)]), Token));
    }

    [Fact]
    public async Task Opening_balance_sets_the_quantity_the_costs_and_the_ledger()
    {
        var (branch, variants) = await SeedAsync(1);

        var result = await MoveAsync(Opening(branch, variants[0], 10, 12m));

        var line = result.Value.ShouldHaveSingleItem();
        line.QuantityChange.ShouldBe(10);
        line.QuantityAfter.ShouldBe(10);
        line.UnitCost.ShouldBe(12m);
        line.CostUnknown.ShouldBeFalse();
        (await GoodsAsync(variants[0], branch)).ShouldBe(10);
        (await BranchCostAsync(variants[0], branch)).ShouldBe(12m);
        (await CompanyCostAsync(variants[0])).ShouldBe(12m);
        (await LastPurchaseCostAsync(variants[0])).ShouldBeNull();
        (await MovementsAsync(variants[0])).ShouldHaveSingleItem().Type.ShouldBe(StockMovementType.OpeningBalance);
    }

    [Fact]
    public async Task Purchases_average_the_cost_and_remember_the_last_one()
    {
        var (branch, variants) = await SeedAsync(1);

        await MoveAsync(Purchase(branch, variants[0], Goods, 10, 10m));
        await MoveAsync(Purchase(branch, variants[0], Goods, 10, 20m));

        (await GoodsAsync(variants[0], branch)).ShouldBe(20);
        (await BranchCostAsync(variants[0], branch)).ShouldBe(15m);
        (await CompanyCostAsync(variants[0])).ShouldBe(15m);
        (await LastPurchaseCostAsync(variants[0])).ShouldBe(20m);
    }

    [Fact]
    public async Task Storage_counts_in_the_average_of_the_branch()
    {
        var (branch, variants) = await SeedAsync(1);

        await MoveAsync(Opening(branch, variants[0], 10, 10m));
        await MoveAsync(Purchase(branch, variants[0], Storage, 10, 20m));

        (await StorageAsync(variants[0], branch)).ShouldBe(10);
        (await BranchCostAsync(variants[0], branch)).ShouldBe(15m);
    }

    [Fact]
    public async Task The_cost_of_the_company_is_weighted_by_what_each_branch_has()
    {
        var (first, variants) = await SeedAsync(1);
        var second = await AddBranchAsync("Second branch");

        await MoveAsync(Opening(first, variants[0], 10, 10m));
        await MoveAsync(Opening(second, variants[0], 30, 20m));

        (await BranchCostAsync(variants[0], first)).ShouldBe(10m);
        (await BranchCostAsync(variants[0], second)).ShouldBe(20m);
        (await CompanyCostAsync(variants[0])).ShouldBe(17.5m);
    }

    [Fact]
    public async Task A_sale_takes_goods_at_the_average_and_leaves_the_average_alone()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));

        var result = await MoveAsync(Move(branch, StockMovementType.SaleOut, Goods, new StockLine(variants[0], 4)));

        var line = result.Value.ShouldHaveSingleItem();
        line.QuantityChange.ShouldBe(-4);
        line.QuantityAfter.ShouldBe(6);
        line.UnitCost.ShouldBe(12m);
        (await BranchCostAsync(variants[0], branch)).ShouldBe(12m);
        (await CompanyCostAsync(variants[0])).ShouldBe(12m);
    }

    [Fact]
    public async Task A_sale_beyond_the_stock_is_refused_and_nothing_is_saved()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        var result = await TryMoveAsync(Move(branch, StockMovementType.SaleOut, Goods, new StockLine(variants[0], 6)));

        result.Error!.Code.ShouldBe("insufficient_stock");
        (await GoodsAsync(variants[0], branch)).ShouldBe(5);
        (await MovementsAsync(variants[0])).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Two_lines_of_one_variant_are_checked_one_after_the_other()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        var result = await TryMoveAsync(Move(
            branch,
            StockMovementType.SaleOut,
            Goods,
            new StockLine(variants[0], 3),
            new StockLine(variants[0], 3)));

        result.Error!.Code.ShouldBe("insufficient_stock");
        (await GoodsAsync(variants[0], branch)).ShouldBe(5);
    }

    [Fact]
    public async Task One_refused_line_refuses_the_whole_request()
    {
        var (branch, variants) = await SeedAsync(2);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        var result = await TryMoveAsync(Move(
            branch,
            StockMovementType.SaleOut,
            Goods,
            new StockLine(variants[0], 2),
            new StockLine(variants[1], 1)));

        result.Error!.Code.ShouldBe("insufficient_stock");
        (await GoodsAsync(variants[0], branch)).ShouldBe(5);
    }

    [Fact]
    public async Task Reserved_goods_cannot_be_sold()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));
        await ReserveAsync(branch, variants[0], 8);

        var refused = await TryMoveAsync(Move(branch, StockMovementType.SaleOut, Goods, new StockLine(variants[0], 3)));
        var sold = await TryMoveAsync(Move(branch, StockMovementType.SaleOut, Goods, new StockLine(variants[0], 2)));

        refused.Error!.Code.ShouldBe("insufficient_stock");
        sold.IsSuccess.ShouldBeTrue();
        (await GoodsAsync(variants[0], branch)).ShouldBe(8);
    }

    [Fact]
    public async Task A_sale_may_go_beyond_the_stock_only_when_the_caller_allows_it_and_it_is_logged()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        var result = await MoveAsync(
            Move(branch, StockMovementType.SaleOut, Goods, new StockLine(variants[0], 7)) with { AllowBeyondStock = true });

        var line = result.Value.ShouldHaveSingleItem();
        line.IsNegativeOverride.ShouldBeTrue();
        line.QuantityAfter.ShouldBe(-2);
        (await GoodsAsync(variants[0], branch)).ShouldBe(-2);
        (await RecordsAsync("Stock.SoldBeyondStock")).ShouldHaveSingleItem()
            .EntityId.ShouldBe(line.MovementId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Only_a_sale_of_goods_may_go_beyond_the_stock()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        var adjustment = await TryMoveAsync(
            Move(branch, StockMovementType.AdjustmentOut, Goods, new StockLine(variants[0], 7)) with { AllowBeyondStock = true });
        var storage = await TryMoveAsync(
            Move(branch, StockMovementType.SaleOut, Storage, new StockLine(variants[0], 1)) with { AllowBeyondStock = true });

        adjustment.Error!.Code.ShouldBe("insufficient_stock");
        storage.Error!.Code.ShouldBe("insufficient_stock");
    }

    [Fact]
    public async Task A_return_without_a_cost_takes_the_average_or_says_the_cost_is_unknown()
    {
        var (branch, variants) = await SeedAsync(2);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        var known = await MoveAsync(Move(branch, StockMovementType.SaleReturnIn, Goods, new StockLine(variants[0], 2)));
        var unknown = await MoveAsync(Move(branch, StockMovementType.SaleReturnIn, Goods, new StockLine(variants[1], 2)));

        known.Value.Single().UnitCost.ShouldBe(12m);
        known.Value.Single().CostUnknown.ShouldBeFalse();
        unknown.Value.Single().UnitCost.ShouldBe(0m);
        unknown.Value.Single().CostUnknown.ShouldBeTrue();
        (await BranchCostAsync(variants[0], branch)).ShouldBe(12m);
        (await BranchCostAsync(variants[1], branch)).ShouldBeNull();
    }

    [Fact]
    public async Task An_adjustment_is_logged_with_its_reason()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 5, 12m));

        await MoveAsync(
            Move(branch, StockMovementType.AdjustmentOut, Goods, new StockLine(variants[0], 1)) with { Reason = "broken" });

        var record = (await RecordsAsync("Stock.Adjusted")).ShouldHaveSingleItem();
        record.Reason.ShouldBe("broken");
        (await MovementsAsync(variants[0])).Last().Reason.ShouldBe("broken");
    }

    [Fact]
    public async Task The_source_of_a_movement_is_kept()
    {
        var (branch, variants) = await SeedAsync(1);

        await MoveAsync(
            Purchase(branch, variants[0], Goods, 3, 5m) with
            {
                SourceType = DocumentType.PurchaseInvoice,
                SourceId = 41,
                SourceLineId = 42,
            });

        var movement = (await MovementsAsync(variants[0])).Single();
        movement.SourceType.ShouldBe(DocumentType.PurchaseInvoice);
        movement.SourceId.ShouldBe(41);
        movement.SourceLineId.ShouldBe(42);
    }

    [Fact]
    public async Task A_transfer_moves_goods_to_storage_with_two_linked_movements()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));

        var result = await TransferAsync(branch, Goods, Storage, new StockLine(variants[0], 4));

        result.Value.Count.ShouldBe(2);
        result.Value[0].Type.ShouldBe(StockMovementType.TransferOut);
        result.Value[0].QuantityAfter.ShouldBe(6);
        result.Value[1].Type.ShouldBe(StockMovementType.TransferIn);
        result.Value[1].QuantityAfter.ShouldBe(4);
        (await GoodsAsync(variants[0], branch)).ShouldBe(6);
        (await StorageAsync(variants[0], branch)).ShouldBe(4);
        (await BranchCostAsync(variants[0], branch)).ShouldBe(12m);

        var movements = (await MovementsAsync(variants[0])).Where(item => item.TransferGroupId != null).ToList();
        movements.Count.ShouldBe(2);
        movements.Select(item => item.TransferGroupId).Distinct().Count().ShouldBe(1);
        (await RecordsAsync("Stock.Transferred")).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_transfer_back_to_goods_works_and_cannot_take_more_than_the_storage_has()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));
        await TransferAsync(branch, Goods, Storage, new StockLine(variants[0], 4));

        var tooMuch = await TryTransferAsync(branch, Storage, Goods, new StockLine(variants[0], 5));
        var back = await TryTransferAsync(branch, Storage, Goods, new StockLine(variants[0], 4));

        tooMuch.Error!.Code.ShouldBe("insufficient_stock");
        back.IsSuccess.ShouldBeTrue();
        (await GoodsAsync(variants[0], branch)).ShouldBe(10);
        (await StorageAsync(variants[0], branch)).ShouldBe(0);
    }

    [Fact]
    public async Task A_transfer_cannot_use_reserved_goods_or_stay_in_one_place()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));
        await ReserveAsync(branch, variants[0], 8);

        var reserved = await TryTransferAsync(branch, Goods, Storage, new StockLine(variants[0], 3));
        var same = await TryTransferAsync(branch, Goods, Goods, new StockLine(variants[0], 1));

        reserved.Error!.Code.ShouldBe("insufficient_stock");
        same.Error!.Type.ShouldBe(ErrorType.Validation);
    }

    [Fact]
    public async Task A_variant_in_an_open_count_does_not_move_in_the_counted_location()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));
        await StartCountAsync(branch, variants[0], Goods);

        var sale = await TryMoveAsync(Move(branch, StockMovementType.SaleOut, Goods, new StockLine(variants[0], 1)));
        var transfer = await TryTransferAsync(branch, Goods, Storage, new StockLine(variants[0], 1));
        var storage = await TryMoveAsync(Purchase(branch, variants[0], Storage, 1, 5m));
        var posting = await TryMoveAsync(Move(branch, StockMovementType.StocktakeOut, Goods, new StockLine(variants[0], 1)));

        sale.Error!.Code.ShouldBe("stock_frozen_by_count");
        transfer.Error!.Code.ShouldBe("stock_frozen_by_count");
        storage.IsSuccess.ShouldBeTrue();
        posting.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Goods_can_be_held_and_let_go()
    {
        var (branch, variants) = await SeedAsync(1);
        await MoveAsync(Opening(branch, variants[0], 10, 12m));

        (await ReserveAsync(branch, variants[0], 6)).IsSuccess.ShouldBeTrue();
        var tooMuch = await TryReserveAsync(branch, variants[0], 5);
        var releaseTooMuch = await TryReleaseAsync(branch, variants[0], 7);
        (await TryReleaseAsync(branch, variants[0], 6)).IsSuccess.ShouldBeTrue();

        tooMuch.Error!.Code.ShouldBe("insufficient_stock");
        releaseTooMuch.Error!.Code.ShouldBe("not_enough_reserved");
        (await GoodsAsync(variants[0], branch)).ShouldBe(10);
        (await ReservedAsync(variants[0], branch)).ShouldBe(0);
        (await MovementsAsync(variants[0])).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Nothing_can_be_held_where_there_is_no_stock()
    {
        var (branch, variants) = await SeedAsync(1);

        var result = await TryReserveAsync(branch, variants[0], 1);
        var release = await TryReleaseAsync(branch, variants[0], 1);

        result.Error!.Code.ShouldBe("insufficient_stock");
        release.Error!.Code.ShouldBe("not_enough_reserved");
    }

    [Fact]
    public async Task A_request_that_makes_no_sense_is_refused_before_anything_is_read()
    {
        var (branch, variants) = await SeedAsync(1);
        var line = new StockLine(variants[0], 1, 1m);

        (await TryMoveAsync(new StockMoveRequest(branch, StockMovementType.PurchaseIn, Goods, [])))
            .Error!.Type.ShouldBe(ErrorType.Validation);
        (await TryMoveAsync(Purchase(branch, variants[0], Goods, 0, 1m)))
            .Error!.Type.ShouldBe(ErrorType.Validation);
        (await TryMoveAsync(new StockMoveRequest(branch, StockMovementType.PurchaseIn, Goods, [new StockLine(variants[0], 1)])))
            .Error!.Type.ShouldBe(ErrorType.Validation);
        (await TryMoveAsync(Purchase(branch, variants[0], Goods, 1, -1m)))
            .Error!.Type.ShouldBe(ErrorType.Validation);
        (await TryMoveAsync(new StockMoveRequest(branch, StockMovementType.TransferIn, Goods, [line])))
            .Error!.Type.ShouldBe(ErrorType.Validation);
        (await TryMoveAsync(new StockMoveRequest(branch, StockMovementType.PurchaseIn, (StockLocation)9, [line])))
            .Error!.Type.ShouldBe(ErrorType.Validation);
    }

    [Fact]
    public async Task An_unknown_branch_or_variant_is_not_found()
    {
        var (branch, variants) = await SeedAsync(1);

        var noBranch = await TryMoveAsync(Opening(branch + 100, variants[0], 1, 1m));
        var noVariant = await TryMoveAsync(Opening(branch, variants[0] + 100, 1, 1m));

        noBranch.Error!.Type.ShouldBe(ErrorType.NotFound);
        noVariant.Error!.Type.ShouldBe(ErrorType.NotFound);
    }

    private static StockMoveRequest Opening(int branch, int variant, int quantity, decimal cost) =>
        Purchase(branch, variant, Goods, quantity, cost) with { Type = StockMovementType.OpeningBalance };

    private static StockMoveRequest Purchase(int branch, int variant, StockLocation location, int quantity, decimal cost) =>
        new(branch, StockMovementType.PurchaseIn, location, [new StockLine(variant, quantity, cost)]);

    private static StockMoveRequest Move(
        int branch,
        StockMovementType type,
        StockLocation location,
        params StockLine[] lines) =>
        new(branch, type, location, lines);

    private Task<Result<IReadOnlyList<StockMovementResult>>> MoveAsync(StockMoveRequest request) =>
        SucceedAsync(service => service.MoveAsync(request, Token));

    private Task<Result<IReadOnlyList<StockMovementResult>>> TryMoveAsync(StockMoveRequest request) =>
        InTransactionAsync(service => service.MoveAsync(request, Token));

    private Task<Result<IReadOnlyList<StockMovementResult>>> TransferAsync(
        int branch,
        StockLocation from,
        StockLocation to,
        params StockLine[] lines) =>
        SucceedAsync(service => service.TransferAsync(new StockTransferRequest(branch, from, to, lines), Token));

    private Task<Result<IReadOnlyList<StockMovementResult>>> TryTransferAsync(
        int branch,
        StockLocation from,
        StockLocation to,
        params StockLine[] lines) =>
        InTransactionAsync(service => service.TransferAsync(new StockTransferRequest(branch, from, to, lines), Token));

    private Task<Result> ReserveAsync(int branch, int variant, int quantity) =>
        SucceedAsync(service => service.ReserveAsync(new StockReserveRequest(branch, [new StockLine(variant, quantity)]), Token));

    private Task<Result> TryReserveAsync(int branch, int variant, int quantity) =>
        InTransactionAsync(service => service.ReserveAsync(new StockReserveRequest(branch, [new StockLine(variant, quantity)]), Token));

    private Task<Result> TryReleaseAsync(int branch, int variant, int quantity) =>
        InTransactionAsync(service => service.ReleaseAsync(new StockReserveRequest(branch, [new StockLine(variant, quantity)]), Token));

    // Commits only what succeeded, as a caller would.
    private async Task<T> InTransactionAsync<T>(Func<IStockService, Task<T>> action)
        where T : Result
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

    private async Task<T> SucceedAsync<T>(Func<IStockService, Task<T>> action)
        where T : Result
    {
        var result = await InTransactionAsync(action);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result;
    }

    private async Task<(int Branch, List<int> Variants)> SeedAsync(int variantCount)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Stock branch" };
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

        context.Branches.Add(branch);
        context.Products.AddRange(products);
        await context.SaveChangesAsync(Token);

        return (branch.Id, products.Select(product => product.Variants.Single().Id).ToList());
    }

    private async Task<int> AddBranchAsync(string name)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = name };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);

        return branch.Id;
    }

    private async Task StartCountAsync(int branch, int variant, StockLocation location)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var count = new StockCount
        {
            BranchId = branch,
            Location = location,
            Number = "SC-000001",
            Scope = StockCountScope.Full,
            Status = StockCountStatus.Counting,
            StartedById = 1,
        };
        count.Lines.Add(new StockCountLine { VariantId = variant });
        context.Add(count);
        await context.SaveChangesAsync(Token);
    }

    private async Task<int> GoodsAsync(int variant, int branch) =>
        await ReadAsync(context => context.StockLevels
            .IgnoreQueryFilters()
            .Where(item => item.VariantId == variant && item.BranchId == branch)
            .Select(item => item.Quantity)
            .SingleOrDefaultAsync(Token));

    private async Task<int> ReservedAsync(int variant, int branch) =>
        await ReadAsync(context => context.StockLevels
            .IgnoreQueryFilters()
            .Where(item => item.VariantId == variant && item.BranchId == branch)
            .Select(item => item.ReservedQuantity)
            .SingleOrDefaultAsync(Token));

    private async Task<int> StorageAsync(int variant, int branch) =>
        await ReadAsync(context => context.StorageLevels
            .IgnoreQueryFilters()
            .Where(item => item.VariantId == variant && item.BranchId == branch)
            .Select(item => item.Quantity)
            .SingleOrDefaultAsync(Token));

    private async Task<decimal?> BranchCostAsync(int variant, int branch) =>
        await ReadAsync(context => context.VariantBranchCosts
            .IgnoreQueryFilters()
            .Where(item => item.VariantId == variant && item.BranchId == branch)
            .Select(item => (decimal?)item.AverageCost)
            .SingleOrDefaultAsync(Token));

    private async Task<decimal?> CompanyCostAsync(int variant) =>
        await ReadAsync(context => context.VariantCosts
            .Where(item => item.VariantId == variant)
            .Select(item => (decimal?)item.AverageCost)
            .SingleOrDefaultAsync(Token));

    private async Task<decimal?> LastPurchaseCostAsync(int variant) =>
        await ReadAsync(context => context.ProductVariants
            .Where(item => item.Id == variant)
            .Select(item => item.LastPurchaseCost)
            .SingleAsync(Token));

    private async Task<List<StockMovement>> MovementsAsync(int variant) =>
        await ReadAsync(context => context.StockMovements
            .IgnoreQueryFilters()
            .Where(item => item.VariantId == variant)
            .OrderBy(item => item.Id)
            .ToListAsync(Token));

    private async Task<List<Elmahata.Domain.Activity.ActivityLog>> RecordsAsync(string action) =>
        await ReadAsync(context => context.ActivityLogs
            .IgnoreQueryFilters()
            .Where(item => item.Action == action)
            .ToListAsync(Token));

    private async Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
