using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Entering what was counted, with quantities and with scanned pieces.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountEntryTests : StockCountTestBase
{
    public StockCountEntryTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Entering_and_posting_need_a_transaction()
    {
        await PrepareAsync();
        await using var scope = CreateScope();

        await Should.ThrowAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<StockCountEntryService>()
                .SaveAsync(1, new CountLinesRequest { Lines = [Line(1, 1)] }, Token));
        await Should.ThrowAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<StockCountPostingService>().PostAsync(1, Token));
    }

    [Fact]
    public async Task A_counted_quantity_is_saved_with_who_counted_it_and_when()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var cable = await AddVariantAsync("Cable");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));

        var result = await EnterOkAsync(started.Id, Line(cover, 8, "  two broken  "));

        result.TotalLines.ShouldBe(2);
        result.CountedLines.ShouldBe(1);
        var line = result.Lines.ShouldHaveSingleItem();
        line.VariantId.ShouldBe(cover);
        line.SystemQuantity.ShouldBe(10);
        line.CountedQuantity.ShouldBe(8);
        line.Difference.ShouldBe(-2);
        line.Reason.ShouldBe("two broken");
        line.CountedById.ShouldBe(OwnerId);
        line.CountedAtUtc.ShouldNotBeNull();
        line.ScannedUnits.ShouldBe(0);
        var untouched = (await LinesAsync(started.Id)).Single(item => item.VariantId == cable);
        untouched.CountedQuantity.ShouldBeNull();
        (await GoodsAsync(cover, Main)).ShouldBe(10);
    }

    [Fact]
    public async Task Zero_is_a_count_and_several_variants_can_be_sent_together()
    {
        await PrepareAsync();
        var first = await AddVariantAsync("First");
        var second = await AddVariantAsync("Second");
        var third = await AddVariantAsync("Third");
        await StockAsync(Main, first, goods: 3);
        var started = await StartOkAsync(Full(Main));

        var result = await EnterOkAsync(started.Id, Line(first, 0, "lost"), Line(second, 0), Line(third, 5, "found"));

        result.CountedLines.ShouldBe(3);
        result.Lines.Select(line => line.CountedQuantity).ShouldBe(new int?[] { 0, 0, 5 });
        result.Lines.Select(line => line.Difference).ShouldBe(new int?[] { -3, 0, 5 });
    }

    [Fact]
    public async Task Entering_a_variant_again_replaces_the_earlier_entry_and_clears_a_blank_reason()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Line(cover, 8, "first"));

        var result = await EnterOkAsync(started.Id, Line(cover, 9, "   "));

        var line = result.Lines.ShouldHaveSingleItem();
        line.CountedQuantity.ShouldBe(9);
        line.Reason.ShouldBeNull();
        result.CountedLines.ShouldBe(1);
    }

    [Fact]
    public async Task A_request_that_is_not_valid_changes_nothing()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        var many = Enumerable.Range(1, 501).Select(id => Line(id, 1)).ToArray();
        var bad = new CountLineEntry[][]
        {
            Array.Empty<CountLineEntry>(),
            many,
            [Line(cover, 1), Line(cover, 2)],
            [Line(cover, -1)],
            [Line(cover, 1_000_001)],
            [Line(cover, 1, new string('x', 301))],
            [Line(0, 1)],
            [new CountLineEntry { VariantId = cover }],
            [new CountLineEntry { VariantId = cover, CountedQuantity = 1, Serials = ["SN-1"] }],
            [new CountLineEntry { VariantId = cover, Serials = [" "] }],
        };

        foreach (var lines in bad)
        {
            var result = await EnterAsync(started.Id, lines);
            result.IsFailure.ShouldBeTrue();
            result.Error!.Type.ShouldBe(ErrorType.Validation);
        }

        (await LinesAsync(started.Id)).ShouldAllBe(line => line.CountedQuantity == null);
        (await EnterOkAsync(started.Id, Line(cover, 1_000_000))).CountedLines.ShouldBe(1);
        (await EnterOkAsync(started.Id, Line(cover, 1, new string('x', 300)))).CountedLines.ShouldBe(1);
    }

    [Fact]
    public async Task A_variant_that_is_not_in_the_count_refuses_the_whole_request()
    {
        await PrepareAsync();
        var inside = await AddVariantAsync("Inside");
        var outside = await AddVariantAsync("Outside");
        var started = await StartOkAsync(Selected(Main, inside));

        var result = await EnterAsync(started.Id, Line(inside, 1), Line(outside, 1));

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await LinesAsync(started.Id)).Single().CountedQuantity.ShouldBeNull();
    }

    [Fact]
    public async Task A_count_that_is_missing_or_not_open_takes_no_entries()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var cancelled = await StartOkAsync(Full(Main));
        await CancelAsync(cancelled.Id);
        var posted = await StartOkAsync(Full(Main));
        await EnterOkAsync(posted.Id, Line(cover, 0));
        await PostOkAsync(posted.Id);

        var missing = await EnterAsync(9999, Line(cover, 1));
        var afterCancel = await EnterAsync(cancelled.Id, Line(cover, 1));
        var afterPost = await EnterAsync(posted.Id, Line(cover, 1));

        missing.Error!.Type.ShouldBe(ErrorType.NotFound);
        afterCancel.Error!.Code.ShouldBe("count_not_open");
        afterPost.Error!.Code.ShouldBe("count_not_open");
        (await LinesAsync(cancelled.Id)).Single().CountedQuantity.ShouldBeNull();
        (await LinesAsync(posted.Id)).Single().CountedQuantity.ShouldBe(0);
    }

    [Fact]
    public async Task Someone_who_is_not_signed_in_or_works_in_another_branch_cannot_enter()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var cover = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        SignInBranchStaff(staff.Id, other);

        var elsewhere = await EnterAsync(started.Id, Line(cover, 1));
        Factory.CurrentUser.Reset();
        var anonymous = await EnterAsync(started.Id, Line(cover, 1));

        elsewhere.Error!.Type.ShouldBe(ErrorType.NotFound);
        anonymous.Error!.Type.ShouldBe(ErrorType.Unauthorized);
        (await LinesAsync(started.Id)).Single().CountedQuantity.ShouldBeNull();
    }

    [Fact]
    public async Task A_variant_with_serial_numbers_is_counted_by_its_scanned_pieces()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2", "SN-3");
        var started = await StartOkAsync(Full(Main));

        var result = await EnterOkAsync(started.Id, Scan(phone, "one missing", "SN-1", "sn-2"));

        var line = result.Lines.ShouldHaveSingleItem();
        line.IsSerialTracked.ShouldBeTrue();
        line.SystemQuantity.ShouldBe(3);
        line.CountedQuantity.ShouldBe(2);
        line.Difference.ShouldBe(-1);
        line.ScannedUnits.ShouldBe(2);
        (await ScannedAsync(started.Id)).ShouldBe(new[] { "SN-1", "SN-2" });
    }

    [Fact]
    public async Task Scanning_again_replaces_the_pieces_and_an_empty_list_is_zero()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2", "SN-3");
        var started = await StartOkAsync(Full(Main));
        await EnterOkAsync(started.Id, Scan(phone, "x", "SN-1", "SN-2"));

        var second = await EnterOkAsync(started.Id, Scan(phone, "x", "SN-2", "SN-3"));
        (await ScannedAsync(started.Id)).ShouldBe(new[] { "SN-2", "SN-3" });
        var none = await EnterOkAsync(started.Id, Scan(phone, "x"));

        second.Lines.Single().ScannedUnits.ShouldBe(2);
        none.Lines.Single().CountedQuantity.ShouldBe(0);
        none.Lines.Single().ScannedUnits.ShouldBe(0);
        (await ScannedAsync(started.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_number_scanned_twice_or_in_other_spellings_counts_once()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "350000000000014", "SN-1");
        var started = await StartOkAsync(Full(Main));
        const string Arabic = "٣٥٠٠٠٠٠٠٠٠٠٠٠١٤";

        var result = await EnterOkAsync(started.Id, Scan(phone, null, Arabic, "350 000-000-000-014", "350000000000014", "sn-1", "SN-1"));

        result.Lines.Single().CountedQuantity.ShouldBe(2);
        (await ScannedAsync(started.Id)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_quantity_with_serial_numbers_must_match_the_scanned_pieces()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        var cover = await AddVariantAsync("Cover");
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2");
        var started = await StartOkAsync(Full(Main));

        var equal = await EnterAsync(started.Id, new CountLineEntry { VariantId = phone, CountedQuantity = 1, Serials = ["SN-1"] });
        var different = await EnterAsync(started.Id, new CountLineEntry { VariantId = phone, CountedQuantity = 2, Serials = ["SN-1"] });
        var noSerials = await EnterAsync(started.Id, Line(phone, 2));
        var onPlain = await EnterAsync(started.Id, new CountLineEntry { VariantId = cover, CountedQuantity = 1, Serials = ["SN-1"] });

        equal.IsSuccess.ShouldBeTrue();
        different.Error!.Type.ShouldBe(ErrorType.Validation);
        noSerials.Error!.Type.ShouldBe(ErrorType.Validation);
        onPlain.Error!.Type.ShouldBe(ErrorType.Validation);
    }

    [Fact]
    public async Task A_number_that_is_not_a_piece_in_stock_of_the_variant_in_the_counted_place_is_refused()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        var tablet = await AddVariantAsync("Tablet", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-SOLD");
        await RegisterUnitsAsync(Main, phone, StockLocation.Storage, "SN-STORE");
        await RegisterUnitsAsync(Main, tablet, StockLocation.Goods, "SN-TABLET");
        await RegisterUnitsAsync(other, phone, StockLocation.Goods, "SN-OTHER");
        await SetUnitAsync("SN-SOLD", unit => unit.Status = ProductUnitStatus.Sold);
        var started = await StartOkAsync(Full(Main));

        var unknown = await EnterAsync(started.Id, Scan(phone, null, "SN-1", "SN-NOPE"));
        var sold = await EnterAsync(started.Id, Scan(phone, null, "SN-SOLD"));
        var storage = await EnterAsync(started.Id, Scan(phone, null, "SN-STORE"));
        var otherVariant = await EnterAsync(started.Id, Scan(phone, null, "SN-TABLET"));
        var otherBranch = await EnterAsync(started.Id, Scan(phone, null, "SN-OTHER"));

        unknown.Error!.Type.ShouldBe(ErrorType.NotFound);
        otherBranch.Error!.Type.ShouldBe(ErrorType.NotFound);
        sold.Error!.Code.ShouldBe("serial_not_in_count");
        storage.Error!.Code.ShouldBe("serial_not_in_count");
        otherVariant.Error!.Code.ShouldBe("serial_not_in_count");
        (await ScannedAsync(started.Id)).ShouldBeEmpty();
        (await LinesAsync(started.Id)).ShouldAllBe(line => line.CountedQuantity == null);
    }

    [Fact]
    public async Task A_bad_number_refuses_the_whole_request_even_for_other_variants()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        var cover = await AddVariantAsync("Cover");
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1");
        var started = await StartOkAsync(Full(Main));

        var result = await EnterAsync(started.Id, Line(cover, 4), Scan(phone, null, "SN-NOPE"));

        result.IsFailure.ShouldBeTrue();
        (await LinesAsync(started.Id)).ShouldAllBe(line => line.CountedQuantity == null);
    }

    [Fact]
    public async Task A_storage_count_takes_the_pieces_of_storage()
    {
        await PrepareAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-GOODS");
        await RegisterUnitsAsync(Main, phone, StockLocation.Storage, "SN-STORE");
        var started = await StartOkAsync(Full(Main, StockLocation.Storage));

        var wrong = await EnterAsync(started.Id, Scan(phone, null, "SN-GOODS"));
        var right = await EnterAsync(started.Id, Scan(phone, null, "SN-STORE"));

        wrong.Error!.Code.ShouldBe("serial_not_in_count");
        right.Value.Lines.Single().CountedQuantity.ShouldBe(1);
    }

    private async Task<List<string>> ScannedAsync(int count) =>
        await ReadAsync(context => context.StockCountUnits
            .Where(scan => scan.StockCountLine.StockCountId == count)
            .Select(scan => scan.ProductUnit.Serial1)
            .OrderBy(serial => serial)
            .ToListAsync(Token));
}
