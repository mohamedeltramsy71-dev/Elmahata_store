using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Starting and cancelling counting sessions on the real database.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountServiceTests : StockCountTestBase
{
    public StockCountServiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Starting_and_cancelling_need_a_transaction()
    {
        await PrepareAsync();
        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<StockCountService>();

        await Should.ThrowAsync<InvalidOperationException>(() => service.StartAsync(Full(Main), Token));
        await Should.ThrowAsync<InvalidOperationException>(() => service.CancelAsync(1, Token));
    }

    [Fact]
    public async Task Starting_needs_a_signed_in_user()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");
        Factory.CurrentUser.Reset();

        var result = await StartAsync(Full(Main));

        result.Error!.Type.ShouldBe(ErrorType.Unauthorized);
        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_full_count_has_a_line_for_every_variant_with_the_quantity_of_that_moment()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var cable = await AddVariantAsync("Cable");
        var never = await AddVariantAsync("Never stocked");
        await StockAsync(Main, cover, goods: 7, storage: 3);
        await StockAsync(Main, cable, goods: 2);

        var started = await StartOkAsync(Full(Main));

        started.Number.ShouldBe("SC-000001");
        started.Status.ShouldBe(StockCountStatus.Counting);
        started.Scope.ShouldBe(StockCountScope.Full);
        started.Location.ShouldBe(StockLocation.Goods);
        started.BranchId.ShouldBe(Main);
        started.LineCount.ShouldBe(3);
        started.StartedById.ShouldBe(OwnerId);
        started.PostedAtUtc.ShouldBeNull();
        started.CategoryId.ShouldBeNull();
        var lines = await LinesAsync(started.Id);
        lines.Select(line => line.VariantId).ShouldBe(new[] { cover, cable, never }.Order());
        lines.Single(line => line.VariantId == cover).SystemQuantity.ShouldBe(7);
        lines.Single(line => line.VariantId == cable).SystemQuantity.ShouldBe(2);
        lines.Single(line => line.VariantId == never).SystemQuantity.ShouldBe(0);
        lines.ShouldAllBe(line => line.CountedQuantity == null && line.Reason == null && line.CountedById == null);
        var saved = await CountAsync(started.Id);
        saved.StartedAtUtc.ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task A_storage_count_takes_the_quantities_of_storage()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 7, storage: 3);

        var started = await StartOkAsync(Full(Main, StockLocation.Storage));

        started.Location.ShouldBe(StockLocation.Storage);
        (await LinesAsync(started.Id)).ShouldHaveSingleItem().SystemQuantity.ShouldBe(3);
    }

    [Fact]
    public async Task Only_the_quantity_of_the_branch_counts()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 7);
        await StockAsync(other, cover, goods: 40);

        var started = await StartOkAsync(Full(other));

        (await LinesAsync(started.Id)).ShouldHaveSingleItem().SystemQuantity.ShouldBe(40);
    }

    [Fact]
    public async Task A_variant_that_is_not_active_joins_only_while_it_has_stock_in_the_counted_place()
    {
        await PrepareAsync();
        var active = await AddVariantAsync("Active");
        var emptyOff = await AddVariantAsync("Empty off", active: false);
        var stockedOff = await AddVariantAsync("Stocked off", active: false);
        var offProduct = await AddVariantAsync("Off product", productActive: false);
        var offProductStocked = await AddVariantAsync("Off product stocked", productActive: false);
        var inStorageOnly = await AddVariantAsync("Storage only off", active: false);
        await StockAsync(Main, stockedOff, goods: 4);
        await StockAsync(Main, offProductStocked, goods: 1);
        await StockAsync(Main, inStorageOnly, goods: 0, storage: 5);

        var started = await StartOkAsync(Full(Main));

        var lines = await LinesAsync(started.Id);
        lines.Select(line => line.VariantId).Order().ShouldBe(new[] { active, stockedOff, offProductStocked }.Order());
        lines.Select(line => line.VariantId).ShouldNotContain(emptyOff);
        lines.Select(line => line.VariantId).ShouldNotContain(offProduct);
        lines.Select(line => line.VariantId).ShouldNotContain(inStorageOnly);
    }

    [Fact]
    public async Task A_count_of_a_category_takes_its_sub_categories_and_nothing_else()
    {
        await PrepareAsync();
        var phones = await AddCategoryAsync("Phones");
        var cases = await AddCategoryAsync("Cases", phones);
        var glass = await AddCategoryAsync("Glass", cases);
        var audio = await AddCategoryAsync("Audio");
        var phone = await AddVariantAsync("Phone", phones);
        var caseVariant = await AddVariantAsync("Case", cases);
        var glassVariant = await AddVariantAsync("Glass cover", glass);
        await AddVariantAsync("Headset", audio);
        await AddVariantAsync("No category");

        var started = await StartOkAsync(ByCategory(Main, phones));

        started.Scope.ShouldBe(StockCountScope.Category);
        started.CategoryId.ShouldBe(phones);
        (await LinesAsync(started.Id)).Select(line => line.VariantId).Order()
            .ShouldBe(new[] { phone, caseVariant, glassVariant }.Order());
    }

    [Fact]
    public async Task A_sub_category_count_does_not_take_its_parent_or_a_category_with_a_similar_id()
    {
        await PrepareAsync();
        var phones = await AddCategoryAsync("Phones");
        var cases = await AddCategoryAsync("Cases", phones);
        await AddVariantAsync("Phone", phones);
        var caseVariant = await AddVariantAsync("Case", cases);

        var started = await StartOkAsync(ByCategory(Main, cases));

        (await LinesAsync(started.Id)).ShouldHaveSingleItem().VariantId.ShouldBe(caseVariant);
    }

    [Fact]
    public async Task A_category_that_does_not_exist_is_refused()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");

        var result = await StartAsync(ByCategory(Main, 9999));

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_category_without_variants_has_nothing_to_count()
    {
        await PrepareAsync();
        var empty = await AddCategoryAsync("Empty");
        await AddVariantAsync("Elsewhere");

        var result = await StartAsync(ByCategory(Main, empty));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_count_of_chosen_variants_takes_those_even_when_they_are_not_active()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second", active: false);
        await AddVariantAsync("Third");

        var started = await StartOkAsync(Selected(Main, second, first, first));

        started.Scope.ShouldBe(StockCountScope.Selected);
        started.LineCount.ShouldBe(2);
        (await LinesAsync(started.Id)).Select(line => line.VariantId).Order().ShouldBe(new[] { first, second }.Order());
    }

    [Fact]
    public async Task A_chosen_variant_that_does_not_exist_refuses_the_whole_request()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");

        var result = await StartAsync(Selected(Main, first, 9999));

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await CountsAsync()).ShouldBe(0);
        (await LineCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_chosen_count_takes_from_one_up_to_five_hundred_variants()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");

        (await StartAsync(Selected(Main))).Error!.Type.ShouldBe(ErrorType.Validation);
        (await StartAsync(Selected(Main, Enumerable.Range(1, 501).ToArray()))).Error!.Type.ShouldBe(ErrorType.Validation);
        (await StartAsync(Selected(Main, 0))).Error!.Type.ShouldBe(ErrorType.Validation);
        (await StartAsync(Selected(Main, -3))).Error!.Type.ShouldBe(ErrorType.Validation);
        (await StartAsync(Selected(Main, first))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task The_scope_data_must_fit_the_kind_of_the_scope()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Cover");
        var category = await AddCategoryAsync("Covers");
        var requests = new[]
        {
            new StartStockCountRequest { BranchId = Main, Scope = StockCountScope.Full, Location = StockLocation.Goods, CategoryId = category },
            new StartStockCountRequest { BranchId = Main, Scope = StockCountScope.Full, Location = StockLocation.Goods, VariantIds = [variant] },
            new StartStockCountRequest { BranchId = Main, Scope = StockCountScope.Category, Location = StockLocation.Goods },
            new StartStockCountRequest { BranchId = Main, Scope = StockCountScope.Category, Location = StockLocation.Goods, CategoryId = category, VariantIds = [variant] },
            new StartStockCountRequest { BranchId = Main, Scope = StockCountScope.Selected, Location = StockLocation.Goods, CategoryId = category, VariantIds = [variant] },
        };

        foreach (var request in requests)
        {
            (await StartAsync(request)).Error!.Type.ShouldBe(ErrorType.Validation);
        }

        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_place_or_a_scope_that_does_not_exist_is_refused()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");

        var place = await StartAsync(new StartStockCountRequest { BranchId = Main, Scope = StockCountScope.Full, Location = (StockLocation)0 });
        var scope = await StartAsync(new StartStockCountRequest { BranchId = Main, Scope = (StockCountScope)9, Location = StockLocation.Goods });

        place.Error!.Type.ShouldBe(ErrorType.Validation);
        scope.Error!.Type.ShouldBe(ErrorType.Validation);
        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_count_without_any_variant_has_nothing_to_count()
    {
        await PrepareAsync();

        var result = await StartAsync(Full(Main));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task The_notes_are_trimmed_kept_or_dropped_when_blank_and_limited()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Cover");

        var trimmed = await StartOkAsync(WithNotes(Selected(Main, variant), "  after closing  "));
        await CancelAsync(trimmed.Id);
        var blank = await StartOkAsync(WithNotes(Selected(Main, variant), "   "));
        await CancelAsync(blank.Id);
        var tooLong = await StartAsync(WithNotes(Selected(Main, variant), new string('x', 501)));
        var longest = await StartOkAsync(WithNotes(Selected(Main, variant), new string('x', 500)));

        trimmed.Notes.ShouldBe("after closing");
        blank.Notes.ShouldBeNull();
        tooLong.Error!.Type.ShouldBe(ErrorType.Validation);
        longest.Notes!.Length.ShouldBe(500);
    }

    [Fact]
    public async Task One_open_count_for_a_branch_and_a_place()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        await StartOkAsync(Full(Main));

        var again = await StartAsync(Full(Main));
        var selected = await StartAsync(Selected(Main, 1));
        var storage = await StartAsync(Full(Main, StockLocation.Storage));
        var elsewhere = await StartAsync(Full(other));

        again.Error!.Code.ShouldBe("count_already_open");
        again.Error.Type.ShouldBe(ErrorType.Conflict);
        selected.Error!.Code.ShouldBe("count_already_open");
        storage.IsSuccess.ShouldBeTrue();
        elsewhere.IsSuccess.ShouldBeTrue();
        (await CountsAsync()).ShouldBe(3);
    }

    [Fact]
    public async Task A_refused_start_leaves_no_number_behind_and_numbers_run_per_branch()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        var first = await StartOkAsync(Full(Main));
        (await StartAsync(Full(Main))).IsFailure.ShouldBeTrue();
        await CancelAsync(first.Id);

        var second = await StartOkAsync(Full(Main));
        var elsewhere = await StartOkAsync(Full(other));

        second.Number.ShouldBe("SC-000002");
        elsewhere.Number.ShouldBe("SC-000001");
    }

    [Fact]
    public async Task A_new_count_can_start_after_the_open_one_is_cancelled_or_closed()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");
        var first = await StartOkAsync(Full(Main));
        await CancelAsync(first.Id);
        var second = await StartOkAsync(Full(Main));
        await ReadAsync(async context =>
        {
            var count = await context.StockCounts.IgnoreQueryFilters().SingleAsync(item => item.Id == second.Id, Token);
            count.Status = StockCountStatus.Posted;
            count.PostedAtUtc = DateTime.UtcNow;
            count.PostedById = OwnerId;
            await context.SaveChangesAsync(Token);

            return 0;
        });

        var third = await StartAsync(Full(Main));

        third.IsSuccess.ShouldBeTrue();
        (await CountsAsync()).ShouldBe(3);
    }

    [Fact]
    public async Task Someone_in_one_branch_counts_only_their_own()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        SignInBranchStaff(staff.Id, other);

        var own = await StartAsync(new StartStockCountRequest { Scope = StockCountScope.Full, Location = StockLocation.Goods });
        var elsewhere = await StartAsync(Full(Main));

        own.Value.BranchId.ShouldBe(other);
        elsewhere.Error!.Type.ShouldBe(ErrorType.Forbidden);
        (await CountsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Someone_without_a_branch_or_asking_for_an_unknown_one_is_refused()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        SignInBranchStaff(staff.Id, branchId: null);

        var noBranch = await StartAsync(Full(Main));
        SignInOwner();
        var unknown = await StartAsync(Full(9999));

        noBranch.Error!.Type.ShouldBe(ErrorType.Forbidden);
        unknown.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Starting_is_written_in_the_activity_log()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Selected(Main, variant));

        var record = (await RecordsOfAsync("StockCount.Started")).ShouldHaveSingleItem();

        record.EntityType.ShouldBe("StockCount");
        record.EntityId.ShouldBe(started.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        record.UserId.ShouldBe(OwnerId);
        (await RecordsOfAsync("StockCount.Cancelled")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_start_writes_nothing_in_the_activity_log()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");
        await StartOkAsync(Full(Main));
        (await StartAsync(Full(Main))).IsFailure.ShouldBeTrue();

        (await RecordsOfAsync("StockCount.Started")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Cancelling_ends_the_count_without_movements_and_keeps_the_lines()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 5);
        var started = await StartOkAsync(Full(Main));
        var movementsBefore = await MovementCountAsync();

        var cancelled = await CancelAsync(started.Id);

        cancelled.Value.Status.ShouldBe(StockCountStatus.Cancelled);
        cancelled.Value.LineCount.ShouldBe(1);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Cancelled);
        (await LinesAsync(started.Id)).ShouldHaveSingleItem().SystemQuantity.ShouldBe(5);
        (await MovementCountAsync()).ShouldBe(movementsBefore);
        (await GoodsAsync(cover, Main)).ShouldBe(5);
        (await RecordsOfAsync("StockCount.Cancelled")).ShouldHaveSingleItem().EntityId
            .ShouldBe(started.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Cancelling_lifts_the_freeze()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 5);
        var started = await StartOkAsync(Full(Main));
        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, StockLocation.Goods, cover, 1))).Error!.Code.ShouldBe(FrozenCode);

        await CancelAsync(started.Id);

        (await TryMoveAsync(Move(Main, StockMovementType.SaleOut, StockLocation.Goods, cover, 1))).IsSuccess.ShouldBeTrue();
        (await GoodsAsync(cover, Main)).ShouldBe(4);
    }

    [Fact]
    public async Task A_count_cannot_be_cancelled_twice_or_after_it_is_posted_or_when_it_is_missing()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        await CancelAsync(started.Id);

        var twice = await CancelAsync(started.Id);
        var missing = await CancelAsync(9999);
        var second = await StartOkAsync(Full(Main));
        await ReadAsync(async context =>
        {
            var count = await context.StockCounts.IgnoreQueryFilters().SingleAsync(item => item.Id == second.Id, Token);
            count.Status = StockCountStatus.Posted;
            await context.SaveChangesAsync(Token);

            return 0;
        });
        var posted = await CancelAsync(second.Id);

        twice.Error!.Code.ShouldBe("count_not_open");
        posted.Error!.Code.ShouldBe("count_not_open");
        missing.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await CountAsync(second.Id)).Status.ShouldBe(StockCountStatus.Posted);
    }

    [Fact]
    public async Task Someone_in_another_branch_cannot_cancel_a_count()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        SignInBranchStaff(staff.Id, other);

        var result = await CancelAsync(started.Id);

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Counting);
    }

    [Fact]
    public async Task The_list_is_paged_newest_first_and_can_be_filtered()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        var first = await StartOkAsync(Full(Main));
        await CancelAsync(first.Id);
        var second = await StartOkAsync(Full(Main, StockLocation.Storage));
        var third = await StartOkAsync(Full(Main));
        await StartOkAsync(Full(other));

        var all = await ListAsync(new StockCountListQuery { BranchId = Main });
        var open = await ListAsync(new StockCountListQuery { BranchId = Main, Status = StockCountStatus.Counting });
        var storage = await ListAsync(new StockCountListQuery { BranchId = Main, Location = StockLocation.Storage });
        var page = await ListAsync(new StockCountListQuery { BranchId = Main, Page = 2, PageSize = 2 });

        all.TotalCount.ShouldBe(3);
        all.Items.Select(item => item.Id).ShouldBe(new[] { third.Id, second.Id, first.Id });
        open.Items.Select(item => item.Id).ShouldBe(new[] { third.Id, second.Id });
        storage.Items.ShouldHaveSingleItem().Id.ShouldBe(second.Id);
        page.Items.ShouldHaveSingleItem().Id.ShouldBe(first.Id);
        page.TotalPages.ShouldBe(2);
        all.Items.ShouldAllBe(item => item.LineCount == 1);
    }

    [Fact]
    public async Task The_list_of_someone_in_one_branch_shows_only_that_branch()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        await StartOkAsync(Full(Main));
        var own = await StartOkAsync(Full(other));
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        SignInBranchStaff(staff.Id, other);

        var list = await ListAsync(new StockCountListQuery());
        var elsewhere = await ListResultAsync(new StockCountListQuery { BranchId = Main });

        list.Items.ShouldHaveSingleItem().Id.ShouldBe(own.Id);
        elsewhere.Error!.Type.ShouldBe(ErrorType.Forbidden);
    }

    [Fact]
    public async Task The_details_show_the_lines_with_their_names_and_no_difference_until_counted()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await StockAsync(Main, cover, goods: 6);
        var started = await StartOkAsync(Full(Main));

        var details = await DetailsAsync(started.Id);

        details.Count.Id.ShouldBe(started.Id);
        details.Lines.Select(line => line.VariantName).ShouldBe(new[] { "Cover", "Phone" });
        var coverLine = details.Lines.Single(line => line.VariantId == cover);
        coverLine.SystemQuantity.ShouldBe(6);
        coverLine.CountedQuantity.ShouldBeNull();
        coverLine.Difference.ShouldBeNull();
        coverLine.IsSerialTracked.ShouldBeFalse();
        details.Lines.Single(line => line.VariantId == phone).IsSerialTracked.ShouldBeTrue();
    }

    [Fact]
    public async Task The_difference_is_the_counted_quantity_minus_the_snapshot()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 6);
        var started = await StartOkAsync(Full(Main));
        await ReadAsync(async context =>
        {
            var line = await context.StockCountLines.IgnoreQueryFilters().SingleAsync(item => item.StockCountId == started.Id, Token);
            line.CountedQuantity = 4;
            await context.SaveChangesAsync(Token);

            return 0;
        });

        var details = await DetailsAsync(started.Id);

        details.Lines.Single().Difference.ShouldBe(-2);
    }

    [Fact]
    public async Task A_count_that_is_missing_or_belongs_to_another_branch_is_not_found()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        var staff = await AddStaffAsync(UserType.DesktopStaff);

        var missing = await DetailsResultAsync(9999);
        SignInBranchStaff(staff.Id, other);
        var elsewhere = await DetailsResultAsync(started.Id);

        missing.Error!.Type.ShouldBe(ErrorType.NotFound);
        elsewhere.Error!.Type.ShouldBe(ErrorType.NotFound);
    }

    private async Task<List<ActivityLog>> RecordsOfAsync(string action) =>
        await ReadAsync(context => context.ActivityLogs
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(record => record.Action == action)
            .ToListAsync(Token));

    private async Task<Result<PagedResult<StockCountListItem>>> ListResultAsync(StockCountListQuery query)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<StockCountReader>().ListAsync(query, Token);
    }

    private async Task<PagedResult<StockCountListItem>> ListAsync(StockCountListQuery query)
    {
        var result = await ListResultAsync(query);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }

    private async Task<Result<StockCountDetails>> DetailsResultAsync(int id)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<StockCountReader>().GetAsync(id, Token);
    }

    private async Task<StockCountDetails> DetailsAsync(int id)
    {
        var result = await DetailsResultAsync(id);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }
}
