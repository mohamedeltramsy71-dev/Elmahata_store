using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>While a count is open, its variants do not move in the counted place.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountFreezeTests : StockCountTestBase
{
    private static readonly StockLocation Goods = StockLocation.Goods;
    private static readonly StockLocation Storage = StockLocation.Storage;

    public StockCountFreezeTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Theory]
    [InlineData(StockMovementType.OpeningBalance)]
    [InlineData(StockMovementType.PurchaseIn)]
    [InlineData(StockMovementType.SaleOut)]
    [InlineData(StockMovementType.SaleReturnIn)]
    [InlineData(StockMovementType.PurchaseReturnOut)]
    [InlineData(StockMovementType.AdjustmentIn)]
    [InlineData(StockMovementType.AdjustmentOut)]
    public async Task Every_kind_of_movement_is_refused_in_the_counted_place(StockMovementType type)
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        await StartOkAsync(Full(Main));
        var movements = await MovementCountAsync();

        var result = await TryMoveAsync(Move(Main, type, Goods, cover, 1, 10m));

        result.Error!.Code.ShouldBe(FrozenCode);
        result.Error.Type.ShouldBe(Elmahata.Application.Common.ErrorType.Conflict);
        (await GoodsAsync(cover, Main)).ShouldBe(10);
        (await MovementCountAsync()).ShouldBe(movements);
    }

    [Fact]
    public async Task A_transfer_is_refused_in_both_directions()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10, storage: 5);
        await StartOkAsync(Full(Main));

        var toStorage = await TryTransferAsync(Main, Goods, Storage, new StockLine(cover, 1));
        var toGoods = await TryTransferAsync(Main, Storage, Goods, new StockLine(cover, 1));

        toStorage.Error!.Code.ShouldBe(FrozenCode);
        toGoods.Error!.Code.ShouldBe(FrozenCode);
        (await GoodsAsync(cover, Main)).ShouldBe(10);
        (await StorageAsync(cover, Main)).ShouldBe(5);
    }

    [Fact]
    public async Task Holding_and_letting_go_of_goods_are_refused_too()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        (await TryReserveAsync(Main, cover, 4)).IsSuccess.ShouldBeTrue();
        await StartOkAsync(Full(Main));

        var hold = await TryReserveAsync(Main, cover, 1);
        var release = await TryReleaseAsync(Main, cover, 1);

        hold.Error!.Code.ShouldBe(FrozenCode);
        release.Error!.Code.ShouldBe(FrozenCode);
        (await ReservedAsync(cover, Main)).ShouldBe(4);
    }

    [Fact]
    public async Task The_moves_of_the_count_itself_are_not_refused()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        await StartOkAsync(Full(Main));

        var out1 = await TryMoveAsync(Move(Main, StockMovementType.StocktakeOut, Goods, cover, 2));
        var in1 = await TryMoveAsync(Move(Main, StockMovementType.StocktakeIn, Goods, cover, 1));

        out1.IsSuccess.ShouldBeTrue();
        in1.IsSuccess.ShouldBeTrue();
        (await GoodsAsync(cover, Main)).ShouldBe(9);
    }

    [Fact]
    public async Task A_goods_count_leaves_storage_alone_and_a_storage_count_leaves_goods_alone()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10, storage: 5);
        var goodsCount = await StartOkAsync(Full(Main));

        var storagePurchase = await TryMoveAsync(Move(Main, StockMovementType.PurchaseIn, Storage, cover, 1, 10m));
        await CancelAsync(goodsCount.Id);
        await StartOkAsync(Full(Main, Storage));
        var goodsSale = await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, cover, 1));
        var storageSale = await TryMoveAsync(Move(Main, StockMovementType.AdjustmentOut, Storage, cover, 1));

        storagePurchase.IsSuccess.ShouldBeTrue();
        goodsSale.IsSuccess.ShouldBeTrue();
        storageSale.Error!.Code.ShouldBe(FrozenCode);
    }

    [Fact]
    public async Task Other_variants_and_other_branches_keep_moving()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var phones = await AddCategoryAsync("Phones");
        var phone = await AddVariantAsync("Phone", phones);
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, phone, goods: 5);
        await StockAsync(Main, cover, goods: 5);
        await StockAsync(other, phone, goods: 5);
        await StartOkAsync(ByCategory(Main, phones));

        var frozen = await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, phone, 1));
        var notInScope = await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, cover, 1));
        var elsewhere = await TryMoveAsync(Move(other, StockMovementType.SaleOut, Goods, phone, 1));

        frozen.Error!.Code.ShouldBe(FrozenCode);
        notInScope.IsSuccess.ShouldBeTrue();
        elsewhere.IsSuccess.ShouldBeTrue();
        (await GoodsAsync(cover, Main)).ShouldBe(4);
        (await GoodsAsync(phone, other)).ShouldBe(4);
    }

    [Fact]
    public async Task A_selected_count_freezes_only_the_chosen_variants()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second");
        await StockAsync(Main, first, goods: 5);
        await StockAsync(Main, second, goods: 5);
        await StartOkAsync(Selected(Main, first));

        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, first, 1))).Error!.Code.ShouldBe(FrozenCode);
        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, second, 1))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task One_frozen_line_refuses_the_whole_request()
    {
        await PrepareAsync();
        var frozen = await AddVariantAsync("Frozen");
        var free = await AddVariantAsync("Free");
        await StockAsync(Main, frozen, goods: 5);
        await StockAsync(Main, free, goods: 5);
        await StartOkAsync(Selected(Main, frozen));

        var result = await TryMoveAsync(new StockMoveRequest(
            Main,
            StockMovementType.SaleOut,
            Goods,
            [new StockLine(free, 2), new StockLine(frozen, 1)]));
        var transfer = await TryTransferAsync(Main, Goods, Storage, new StockLine(free, 2), new StockLine(frozen, 1));

        result.Error!.Code.ShouldBe(FrozenCode);
        transfer.Error!.Code.ShouldBe(FrozenCode);
        (await GoodsAsync(free, Main)).ShouldBe(5);
        (await StorageAsync(free, Main)).ShouldBe(0);
    }

    [Fact]
    public async Task A_variant_created_after_the_start_is_not_in_the_count_and_is_not_frozen()
    {
        await PrepareAsync();
        var old = await AddVariantAsync("Old");
        await StockAsync(Main, old, goods: 5);
        var started = await StartOkAsync(Full(Main));

        var later = await AddVariantAsync("Later");
        var purchase = await TryMoveAsync(Move(Main, StockMovementType.PurchaseIn, Goods, later, 3, 10m));

        purchase.IsSuccess.ShouldBeTrue();
        (await LinesAsync(started.Id)).ShouldHaveSingleItem().VariantId.ShouldBe(old);
    }

    [Fact]
    public async Task A_variant_that_was_not_active_without_stock_is_not_frozen()
    {
        await PrepareAsync();
        var active = await AddVariantAsync("Active");
        var off = await AddVariantAsync("Off", active: false);
        await StockAsync(Main, active, goods: 5);
        await StartOkAsync(Full(Main));

        var result = await TryMoveAsync(Move(Main, StockMovementType.PurchaseIn, Goods, off, 3, 10m));

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task The_snapshot_is_the_quantity_when_the_count_started_and_it_does_not_move_after()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, cover, 3))).IsSuccess.ShouldBeTrue();
        var started = await StartOkAsync(Full(Main));

        for (var round = 0; round < 3; round++)
        {
            (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, cover, 1))).IsFailure.ShouldBeTrue();
        }

        (await LinesAsync(started.Id)).Single().SystemQuantity.ShouldBe(7);
        (await GoodsAsync(cover, Main)).ShouldBe(7);
    }

    [Fact]
    public async Task A_frozen_variant_moves_again_after_the_count_is_cancelled()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10, storage: 2);
        var started = await StartOkAsync(Full(Main));
        await CancelAsync(started.Id);

        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, Goods, cover, 1))).IsSuccess.ShouldBeTrue();
        (await TryTransferAsync(Main, Goods, Storage, new StockLine(cover, 1))).IsSuccess.ShouldBeTrue();
        (await TryReserveAsync(Main, cover, 1)).IsSuccess.ShouldBeTrue();
        (await TryReleaseAsync(Main, cover, 1)).IsSuccess.ShouldBeTrue();
    }
}
