using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Posting a counted session: movements, written off pieces, the freeze and the refusals.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountPostingTests : StockCountTestBase
{
    public StockCountPostingTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task A_surplus_becomes_a_stocktake_in_with_the_reason_and_the_source_of_the_line()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 13, "found in a drawer"));

        var posted = await PostOkAsync(started.Id);

        posted.Count.Status.ShouldBe(StockCountStatus.Posted);
        posted.Count.PostedById.ShouldBe(OwnerId);
        posted.Count.PostedAtUtc.ShouldNotBeNull();
        posted.LinesWithDifference.ShouldBe(1);
        posted.Movements.ShouldBe(1);
        posted.UnitsWrittenOff.ShouldBe(0);
        var movement = (await MovementsAsync(cover, StockMovementType.StocktakeIn)).ShouldHaveSingleItem();
        var line = (await LinesAsync(started.Id)).Single();
        movement.QuantityChange.ShouldBe(3);
        movement.QuantityAfter.ShouldBe(13);
        movement.Location.ShouldBe(StockLocation.Goods);
        movement.Reason.ShouldBe("found in a drawer");
        movement.SourceType.ShouldBe(DocumentType.StockCount);
        movement.SourceId.ShouldBe(started.Id);
        movement.SourceLineId.ShouldBe(line.Id);
        movement.UnitCost.ShouldBe(10m);
        movement.CostUnknown.ShouldBeFalse();
        (await GoodsAsync(cover, Main)).ShouldBe(13);
        var saved = await CountAsync(started.Id);
        saved.Status.ShouldBe(StockCountStatus.Posted);
        saved.PostedById.ShouldBe(OwnerId);
    }

    [Fact]
    public async Task A_shortage_becomes_a_stocktake_out()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 4, "stolen"));

        await PostOkAsync(started.Id);

        var movement = (await MovementsAsync(cover, StockMovementType.StocktakeOut)).ShouldHaveSingleItem();
        movement.QuantityChange.ShouldBe(-6);
        movement.QuantityAfter.ShouldBe(4);
        (await GoodsAsync(cover, Main)).ShouldBe(4);
    }

    [Fact]
    public async Task A_line_without_a_difference_needs_no_reason_and_makes_no_movement()
    {
        await PrepareAsync();
        var same = await AddVariantAsync("Same");
        var changed = await AddVariantAsync("Changed");
        await StockAsync(Main, same, goods: 5);
        await StockAsync(Main, changed, goods: 5);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(same, 5), Line(changed, 6, "found"));
        var before = await MovementCountAsync();

        var posted = await PostOkAsync(started.Id);

        posted.LinesWithDifference.ShouldBe(1);
        posted.Movements.ShouldBe(1);
        (await MovementCountAsync()).ShouldBe(before + 1);
        (await MovementsAsync(same, StockMovementType.StocktakeIn)).ShouldBeEmpty();
        (await MovementsAsync(same, StockMovementType.StocktakeOut)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_count_without_any_difference_is_posted_with_no_movement()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 5);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 5));
        var before = await MovementCountAsync();

        var posted = await PostOkAsync(started.Id);

        posted.Movements.ShouldBe(0);
        posted.LinesWithDifference.ShouldBe(0);
        (await MovementCountAsync()).ShouldBe(before);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Posted);
    }

    [Fact]
    public async Task Several_variants_post_each_with_its_own_movement()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second");
        var third = await AddVariantAsync("Third");
        await StockAsync(Main, first, goods: 10);
        await StockAsync(Main, second, goods: 10);
        await StockAsync(Main, third, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(first, 12, "a"), Line(second, 7, "b"), Line(third, 10));

        var posted = await PostOkAsync(started.Id);

        posted.LinesWithDifference.ShouldBe(2);
        posted.Movements.ShouldBe(2);
        (await GoodsAsync(first, Main)).ShouldBe(12);
        (await GoodsAsync(second, Main)).ShouldBe(7);
        (await GoodsAsync(third, Main)).ShouldBe(10);
        (await MovementsAsync(first, StockMovementType.StocktakeIn)).Single().Reason.ShouldBe("a");
        (await MovementsAsync(second, StockMovementType.StocktakeOut)).Single().Reason.ShouldBe("b");
    }

    [Fact]
    public async Task A_count_of_storage_changes_storage_only()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10, storage: 6);
        var started = await StartOkAsync(Full(Main, StockLocation.Storage));
        await EnterOkAsync(started.Id, Line(cover, 4, "damp"));

        await PostOkAsync(started.Id);

        (await StorageAsync(cover, Main)).ShouldBe(4);
        (await GoodsAsync(cover, Main)).ShouldBe(10);
        (await MovementsAsync(cover, StockMovementType.StocktakeOut)).Single().Location.ShouldBe(StockLocation.Storage);
    }

    [Fact]
    public async Task A_variant_that_had_no_stock_gets_its_first_quantity_from_the_count()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 3, "found"));

        await PostOkAsync(started.Id);

        (await GoodsAsync(cover, Main)).ShouldBe(3);
    }

    [Fact]
    public async Task Posting_lifts_the_freeze_and_closes_the_session()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 10));
        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, StockLocation.Goods, cover, 1))).Error!.Code.ShouldBe(FrozenCode);

        await PostOkAsync(started.Id);

        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, StockLocation.Goods, cover, 1))).IsSuccess.ShouldBeTrue();
        (await PostCountAsync(started.Id)).Error!.Code.ShouldBe("count_not_open");
        (await CancelAsync(started.Id)).Error!.Code.ShouldBe("count_not_open");
        (await EnterAsync(started.Id, Line(cover, 1))).Error!.Code.ShouldBe("count_not_open");
        (await StartAsync(Full(Main))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Posting_is_written_in_the_activity_log()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 9, "broken"));
        await PostOkAsync(started.Id);

        var record = (await RecordsOfAsync("StockCount.Posted")).ShouldHaveSingleItem();

        record.EntityType.ShouldBe("StockCount");
        record.EntityId.ShouldBe(started.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        record.UserId.ShouldBe(OwnerId);
    }

    [Fact]
    public async Task A_count_with_uncounted_lines_is_refused_and_zero_must_be_written()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second");
        await StockAsync(Main, first, goods: 5);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(first, 4, "lost"));
        var before = await MovementCountAsync();

        var refused = await PostCountAsync(started.Id);
        await EnterOkAsync(started.Id, Line(second, 0));
        var accepted = await PostCountAsync(started.Id);

        refused.Error!.Code.ShouldBe("count_incomplete");
        refused.Error.Type.ShouldBe(ErrorType.Conflict);
        refused.Error.Message.ShouldContain("1");
        accepted.IsSuccess.ShouldBeTrue();
        (await MovementCountAsync()).ShouldBe(before + 1);
    }

    [Fact]
    public async Task Every_difference_needs_a_reason_and_nothing_is_posted_without_it()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second");
        await StockAsync(Main, first, goods: 5);
        await StockAsync(Main, second, goods: 5);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(first, 4, "lost"), Line(second, 6, "   "));
        var before = await MovementCountAsync();

        var refused = await PostCountAsync(started.Id);

        refused.Error!.Code.ShouldBe("reason_required");
        refused.Error.Type.ShouldBe(ErrorType.Validation);
        (await MovementCountAsync()).ShouldBe(before);
        (await GoodsAsync(first, Main)).ShouldBe(5);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Counting);
        await EnterOkAsync(started.Id, Line(second, 6, "found"));
        (await PostCountAsync(started.Id)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_balance_that_changed_after_the_start_is_refused_and_nothing_is_posted()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second");
        await StockAsync(Main, first, goods: 5);
        await StockAsync(Main, second, goods: 5);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(first, 4, "lost"), Line(second, 3, "lost"));
        await ReadAsync(async context =>
        {
            var level = await context.StockLevels.IgnoreQueryFilters()
                .SingleAsync(item => item.VariantId == second && item.BranchId == Main, Token);
            level.Quantity += 1;
            await context.SaveChangesAsync(Token);

            return 0;
        });
        var before = await MovementCountAsync();

        var refused = await PostCountAsync(started.Id);

        refused.Error!.Code.ShouldBe("stock_changed_during_count");
        refused.Error.Type.ShouldBe(ErrorType.Conflict);
        (await MovementCountAsync()).ShouldBe(before);
        (await GoodsAsync(first, Main)).ShouldBe(5);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Counting);
    }

    [Fact]
    public async Task A_count_below_the_reserved_quantity_is_refused_and_at_it_is_posted()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        (await TryReserveAsync(Main, cover, 4)).IsSuccess.ShouldBeTrue();
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 3, "lost"));
        var before = await MovementCountAsync();

        var refused = await PostCountAsync(started.Id);
        await EnterOkAsync(started.Id, Line(cover, 4, "lost"));
        var accepted = await PostCountAsync(started.Id);

        refused.Error!.Code.ShouldBe("count_below_reserved");
        accepted.IsSuccess.ShouldBeTrue();
        (await MovementCountAsync()).ShouldBe(before + 1);
        (await GoodsAsync(cover, Main)).ShouldBe(4);
        (await ReservedAsync(cover, Main)).ShouldBe(4);
    }

    [Fact]
    public async Task Pieces_in_stock_that_were_not_scanned_are_written_off_one_movement_each()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2", "SN-3");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Scan(phone, "not on the shelf", "SN-1", "SN-2"));

        var posted = await PostOkAsync(started.Id);

        posted.UnitsWrittenOff.ShouldBe(1);
        posted.Movements.ShouldBe(1);
        posted.LinesWithDifference.ShouldBe(1);
        var missing = await UnitAsync("SN-3");
        missing.Status.ShouldBe(ProductUnitStatus.WrittenOff);
        (await UnitAsync("SN-1")).Status.ShouldBe(ProductUnitStatus.InStock);
        (await UnitAsync("SN-2")).Status.ShouldBe(ProductUnitStatus.InStock);
        var movement = (await MovementsAsync(phone, StockMovementType.StocktakeOut)).ShouldHaveSingleItem();
        movement.ProductUnitId.ShouldBe(missing.Id);
        movement.QuantityChange.ShouldBe(-1);
        movement.QuantityAfter.ShouldBe(2);
        movement.Reason.ShouldBe("not on the shelf");
        movement.SourceId.ShouldBe(started.Id);
        (await GoodsAsync(phone, Main)).ShouldBe(2);
    }

    [Fact]
    public async Task When_no_piece_is_scanned_all_of_them_are_written_off()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2", "SN-3");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Scan(phone, "empty shelf"));

        var posted = await PostOkAsync(started.Id);

        posted.UnitsWrittenOff.ShouldBe(3);
        posted.Movements.ShouldBe(3);
        (await GoodsAsync(phone, Main)).ShouldBe(0);
        var line = (await LinesAsync(started.Id)).Single();
        var movements = await MovementsAsync(phone, StockMovementType.StocktakeOut);
        movements.Select(movement => movement.QuantityAfter).ShouldBe(new[] { 2, 1, 0 });
        movements.ShouldAllBe(movement => movement.QuantityChange == -1
            && movement.SourceType == DocumentType.StockCount
            && movement.SourceId == started.Id
            && movement.SourceLineId == line.Id
            && movement.Location == StockLocation.Goods
            && movement.Reason == "empty shelf");

        var writtenOff = new List<long?>();
        foreach (var serial in new[] { "SN-1", "SN-2", "SN-3" })
        {
            var unit = await UnitAsync(serial);
            unit.Status.ShouldBe(ProductUnitStatus.WrittenOff);
            writtenOff.Add(unit.Id);
        }

        movements.Select(movement => movement.ProductUnitId).ShouldBe(writtenOff.OrderBy(id => id));
    }

    [Fact]
    public async Task When_every_piece_is_scanned_nothing_is_written_off()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Scan(phone, null, "SN-1", "SN-2"));
        var before = await MovementCountAsync();

        var posted = await PostOkAsync(started.Id);

        posted.Movements.ShouldBe(0);
        posted.UnitsWrittenOff.ShouldBe(0);
        (await MovementCountAsync()).ShouldBe(before);
        (await UnitAsync("SN-1")).Status.ShouldBe(ProductUnitStatus.InStock);
        (await GoodsAsync(phone, Main)).ShouldBe(2);
    }

    [Fact]
    public async Task A_piece_that_left_stock_after_the_scan_stops_the_posting()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2", "SN-3");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Scan(phone, "gone", "SN-1", "SN-2"));
        await SetUnitAsync("SN-3", unit => unit.Status = ProductUnitStatus.Sold);
        var before = await MovementCountAsync();

        var refused = await PostCountAsync(started.Id);

        refused.Error!.Code.ShouldBe("stock_changed_during_count");
        (await MovementCountAsync()).ShouldBe(before);
        (await UnitAsync("SN-1")).Status.ShouldBe(ProductUnitStatus.InStock);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Counting);
    }

    [Fact]
    public async Task Plain_and_serial_variants_post_together()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        var cover = await AddVariantAsync("Cover");
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Scan(phone, "gone", "SN-1"), Line(cover, 12, "found"));

        var posted = await PostOkAsync(started.Id);

        posted.Movements.ShouldBe(2);
        posted.UnitsWrittenOff.ShouldBe(1);
        (await GoodsAsync(phone, Main)).ShouldBe(1);
        (await GoodsAsync(cover, Main)).ShouldBe(12);
    }

    [Fact]
    public async Task Someone_in_another_branch_or_without_signing_in_cannot_post()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var cover = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 0));
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        SignInBranchStaff(staff.Id, other);

        var elsewhere = await PostCountAsync(started.Id);
        Factory.CurrentUser.Reset();
        var anonymous = await PostCountAsync(started.Id);
        var missing = await PostCountAsync(9999);

        elsewhere.Error!.Type.ShouldBe(ErrorType.NotFound);
        anonymous.Error!.Type.ShouldBe(ErrorType.Unauthorized);
        missing.Error!.Type.ShouldBe(ErrorType.Unauthorized);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Counting);
    }

    [Fact]
    public async Task A_cancelled_count_cannot_be_posted_and_posting_one_branch_leaves_the_other_alone()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 5);
        await StockAsync(other, cover, goods: 7);
        var cancelled = await StartOkAsync(Full(other));
        await EnterOkAsync(cancelled.Id, Line(cover, 1, "x"));
        await CancelAsync(cancelled.Id);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 4, "lost"));

        var refused = await PostCountAsync(cancelled.Id);
        await PostOkAsync(started.Id);

        refused.Error!.Code.ShouldBe("count_not_open");
        (await GoodsAsync(cover, Main)).ShouldBe(4);
        (await GoodsAsync(cover, other)).ShouldBe(7);
    }

    private async Task<List<ActivityLog>> RecordsOfAsync(string action) =>
        await ReadAsync(context => context.ActivityLogs
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(record => record.Action == action)
            .ToListAsync(Token));
}
