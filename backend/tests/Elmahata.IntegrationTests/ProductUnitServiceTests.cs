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

/// <summary>Registering pieces by serial number on the real database.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ProductUnitServiceTests : DatabaseTest
{
    private const string First = "350000000000014";
    private const string Second = "350000000000022";
    private const string Third = "350000000000030";
    private const string Fourth = "350000000000048";
    private const string Fifth = "350000000000055";

    public ProductUnitServiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Registering_needs_a_transaction()
    {
        var seed = await SeedAsync();
        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductUnitService>();

        await Should.ThrowAsync<InvalidOperationException>(
            () => service.RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)), Token));
    }

    [Fact]
    public async Task A_piece_is_saved_with_its_quantity_cost_and_ledger_line()
    {
        var seed = await SeedAsync();

        var result = await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, cost: 800m)));

        var registered = result.Value.ShouldHaveSingleItem();
        registered.Reused.ShouldBeFalse();
        registered.Serial1.ShouldBe(First);
        var unit = (await UnitsAsync()).ShouldHaveSingleItem();
        unit.Id.ShouldBe(registered.UnitId);
        unit.Status.ShouldBe(ProductUnitStatus.InStock);
        unit.Location.ShouldBe(StockLocation.Goods);
        unit.BranchId.ShouldBe(seed.Branch);
        unit.UnitCost.ShouldBe(800m);
        unit.Condition.ShouldBe(ProductUnitCondition.New);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
        (await BranchCostAsync(seed.Tracked[0], seed.Branch)).ShouldBe(800m);
        (await CompanyCostAsync(seed.Tracked[0])).ShouldBe(800m);
        var movement = (await MovementsAsync(seed.Tracked[0])).ShouldHaveSingleItem();
        movement.Type.ShouldBe(StockMovementType.PurchaseIn);
        movement.ProductUnitId.ShouldBe(unit.Id);
        movement.Id.ShouldBe(registered.MovementId);
        movement.QuantityChange.ShouldBe(1);
        movement.UnitCost.ShouldBe(800m);
    }

    [Fact]
    public async Task An_opening_balance_registers_pieces_without_a_last_purchase_cost()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, StockMovementType.OpeningBalance, StockLocation.Goods, Entry(seed.Tracked[0], First, 500m)));

        (await MovementsAsync(seed.Tracked[0])).ShouldHaveSingleItem().Type.ShouldBe(StockMovementType.OpeningBalance);
        (await LastPurchaseCostAsync(seed.Tracked[0])).ShouldBeNull();
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
    }

    [Fact]
    public async Task Several_pieces_raise_the_quantity_and_average_the_cost_one_after_the_other()
    {
        var seed = await SeedAsync();

        var result = await RegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First, 100m),
            Entry(seed.Tracked[0], Second, 200m),
            Entry(seed.Tracked[0], Third, 300m)));

        result.Value.Count.ShouldBe(3);
        (await UnitsAsync()).Count.ShouldBe(3);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(3);
        (await BranchCostAsync(seed.Tracked[0], seed.Branch)).ShouldBe(200m);
        (await CompanyCostAsync(seed.Tracked[0])).ShouldBe(200m);
        (await LastPurchaseCostAsync(seed.Tracked[0])).ShouldBe(300m);
        var movements = await MovementsAsync(seed.Tracked[0]);
        movements.Count.ShouldBe(3);
        movements.Select(movement => movement.ProductUnitId).Distinct().Count().ShouldBe(3);
        movements.Select(movement => movement.QuantityAfter).ShouldBe(new[] { 1, 2, 3 });
    }

    [Fact]
    public async Task The_results_come_back_in_the_order_of_the_request()
    {
        var seed = await SeedAsync();

        var result = await RegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], Third),
            Entry(seed.Tracked[0], First),
            Entry(seed.Tracked[0], Second)));

        result.Value.Select(item => item.Serial1).ShouldBe(new[] { Third, First, Second });
        result.Value.Select(item => item.UnitId).Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public async Task Pieces_of_two_variants_move_their_own_quantities_and_costs()
    {
        var seed = await SeedAsync(2);

        await RegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First, 100m),
            Entry(seed.Tracked[1], Second, 400m),
            Entry(seed.Tracked[0], Third, 300m)));

        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(2);
        (await GoodsAsync(seed.Tracked[1], seed.Branch)).ShouldBe(1);
        (await BranchCostAsync(seed.Tracked[0], seed.Branch)).ShouldBe(200m);
        (await BranchCostAsync(seed.Tracked[1], seed.Branch)).ShouldBe(400m);
    }

    [Fact]
    public async Task Pieces_can_come_into_storage()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(
            seed.Branch,
            StockMovementType.PurchaseIn,
            StockLocation.Storage,
            Entry(seed.Tracked[0], First, 100m)));

        (await UnitsAsync()).ShouldHaveSingleItem().Location.ShouldBe(StockLocation.Storage);
        (await StorageAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(0);
        (await BranchCostAsync(seed.Tracked[0], seed.Branch)).ShouldBe(100m);
    }

    [Fact]
    public async Task The_average_of_the_branch_counts_goods_and_storage_together()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 100m)));

        await RegisterAsync(Request(
            seed.Branch,
            StockMovementType.PurchaseIn,
            StockLocation.Storage,
            Entry(seed.Tracked[0], Second, 300m)));

        (await BranchCostAsync(seed.Tracked[0], seed.Branch)).ShouldBe(200m);
    }

    [Fact]
    public async Task The_cost_of_the_company_is_weighted_by_what_each_branch_has()
    {
        var seed = await SeedAsync();
        var second = await AddBranchAsync("Second branch");

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 100m)));
        await RegisterAsync(Request(second, Entry(seed.Tracked[0], Second, 200m), Entry(seed.Tracked[0], Third, 200m)));

        (await CompanyCostAsync(seed.Tracked[0])).ShouldBe(166.6667m);
    }

    [Fact]
    public async Task The_condition_notes_warranty_and_purchase_line_are_kept()
    {
        var seed = await SeedAsync();
        var warranty = new DateTime(2027, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        long purchaseLineId;

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<Elmahata.Infrastructure.Persistence.AppDbContext>();
            var supplier = new Elmahata.Domain.Suppliers.Supplier
            {
                Kind = Elmahata.Domain.Suppliers.SupplierKind.Company,
                Name = "Test Supplier",
            };
            var invoice = new Elmahata.Domain.Purchasing.PurchaseInvoice
            {
                Number = "P-0001",
                BranchId = seed.Branch,
                Supplier = supplier,
                InvoiceDateUtc = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                Total = 100m,
            };
            var line = new Elmahata.Domain.Purchasing.PurchaseInvoiceLine
            {
                PurchaseInvoice = invoice,
                VariantId = seed.Tracked[0],
                Location = StockLocation.Goods,
                Quantity = 1,
                UnitCost = 100m,
                LineTotal = 100m,
            };
            context.PurchaseInvoiceLines.Add(line);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            purchaseLineId = line.Id;
        }

        await RegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First, 100m) with { Condition = ProductUnitCondition.Used } with
            {
                ConditionNotes = "  scratched screen  ",
                PurchaseLineId = purchaseLineId,
                WarrantyEndsAtUtc = warranty,
            }));

        var unit = (await UnitsAsync()).ShouldHaveSingleItem();
        unit.Condition.ShouldBe(ProductUnitCondition.Used);
        unit.ConditionNotes.ShouldBe("scratched screen");
        unit.PurchaseLineId.ShouldBe(purchaseLineId);
        unit.WarrantyEndsAtUtc.ShouldBe(warranty);
    }

    [Fact]
    public async Task Blank_notes_are_not_kept()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First) with { ConditionNotes = "   " }));

        (await UnitsAsync()).ShouldHaveSingleItem().ConditionNotes.ShouldBeNull();
    }

    [Fact]
    public async Task The_source_and_reason_reach_the_ledger()
    {
        var seed = await SeedAsync();
        var request = Request(seed.Branch, Entry(seed.Tracked[0], First)) with
        {
            SourceType = Elmahata.Domain.Numbering.DocumentType.PurchaseInvoice,
            SourceId = 41,
            Reason = "first delivery",
        };

        await RegisterAsync(request);

        var movement = (await MovementsAsync(seed.Tracked[0])).ShouldHaveSingleItem();
        movement.SourceType.ShouldBe(Elmahata.Domain.Numbering.DocumentType.PurchaseInvoice);
        movement.SourceId.ShouldBe(41);
        movement.Reason.ShouldBe("first delivery");
    }

    [Fact]
    public async Task A_second_number_is_saved_for_a_dual_sim_piece()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: Second)));

        var unit = (await UnitsAsync()).ShouldHaveSingleItem();
        unit.Serial1.ShouldBe(First);
        unit.Serial2.ShouldBe(Second);
    }

    [Fact]
    public async Task A_blank_second_number_is_saved_as_nothing()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: "   ")));

        (await UnitsAsync()).ShouldHaveSingleItem().Serial2.ShouldBeNull();
    }

    [Fact]
    public async Task An_imei_written_in_arabic_digits_is_saved_in_latin_digits()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], "٣٥٠٠٠٠٠٠٠٠٠٠٠١٤", serial2: "۳۵۰۰۰۰۰۰۰۰۰۰۰۲۲")));

        var unit = (await UnitsAsync()).ShouldHaveSingleItem();
        unit.Serial1.ShouldBe(First);
        unit.Serial2.ShouldBe(Second);
    }

    [Fact]
    public async Task An_imei_with_spaces_and_dashes_is_saved_compact()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], " 35-000000-000001-4 ")));

        (await UnitsAsync()).ShouldHaveSingleItem().Serial1.ShouldBe(First);
    }

    [Fact]
    public async Task A_serial_that_is_not_an_imei_is_saved_as_it_is()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], "  C02XK1ABJGH5  ")));

        (await UnitsAsync()).ShouldHaveSingleItem().Serial1.ShouldBe("C02XK1ABJGH5");
    }

    [Fact]
    public async Task The_same_imei_in_two_spellings_is_one_number()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], "٣٥٠٠٠٠٠٠٠٠٠٠٠١٤")));

        result.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("350000000000015")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345")]
    [InlineData("٣٥٠٠٠٠٠٠٠٠٠٠٠١٥")]
    public async Task A_wrong_or_blank_number_is_refused_and_nothing_is_saved(string serial)
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], serial)));

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task A_wrong_second_number_is_refused()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: "350000000000023")));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task A_number_longer_than_the_column_is_refused()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], new string('A', 41))));
        var longest = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], new string('B', 40))));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        longest.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task The_two_numbers_of_a_piece_must_differ()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: "٣٥٠٠٠٠٠٠٠٠٠٠٠١٤")));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task A_number_repeated_in_one_request_is_refused()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First),
            Entry(seed.Tracked[0], "35-000000-000001-4")));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task The_first_number_of_one_piece_cannot_be_the_second_of_another_in_one_request()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First, serial2: Second),
            Entry(seed.Tracked[0], Second)));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task One_bad_piece_saves_none_of_the_others()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First),
            Entry(seed.Tracked[0], Second),
            Entry(seed.Tracked[0], "350000000000099")));

        result.IsFailure.ShouldBeTrue();
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task A_number_in_the_shop_cannot_be_registered_again()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 100m)));

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 900m)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        result.Error.Message.ShouldContain(First);
        (await UnitsAsync()).ShouldHaveSingleItem().UnitCost.ShouldBe(100m);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
        (await MovementsAsync(seed.Tracked[0])).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_duplicate_in_the_second_position_saves_the_first_piece_of_the_request_nowhere()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], Second),
            Entry(seed.Tracked[0], First)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).ShouldHaveSingleItem().Serial1.ShouldBe(First);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
    }

    [Fact]
    public async Task A_serial_is_the_same_in_any_letter_case()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], "abc-123")));

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], "ABC-123")));

        result.Error!.Code.ShouldBe("duplicate_serial");
    }

    [Fact]
    public async Task A_number_is_unique_across_variants_and_branches()
    {
        var seed = await SeedAsync(2);
        var other = await AddBranchAsync("Other branch");
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        var otherVariant = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[1], First)));
        var otherBranch = await TryRegisterAsync(Request(other, Entry(seed.Tracked[0], First)));

        otherVariant.Error!.Code.ShouldBe("duplicate_serial");
        otherBranch.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_first_number_cannot_be_the_second_number_of_a_piece_in_the_shop()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: Second)));

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Second)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_second_number_cannot_be_the_first_number_of_a_piece_in_the_shop()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Second, serial2: First)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_second_number_cannot_be_the_second_number_of_a_piece_in_the_shop()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: Third)));

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Second, serial2: Third)));

        result.Error!.Code.ShouldBe("duplicate_serial");
    }

    [Fact]
    public async Task A_defective_piece_is_still_in_the_shop_so_its_number_is_taken()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));
        await SetStatusAsync(First, ProductUnitStatus.Defective);

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        result.Error!.Code.ShouldBe("duplicate_serial");
    }

    [Fact]
    public async Task A_sold_piece_that_comes_back_uses_its_old_record()
    {
        var seed = await SeedAsync();
        var first = await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 100m)));
        await SellAsync(seed.Branch, First);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(0);

        var again = await RegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First, 40m) with { Condition = ProductUnitCondition.Used, ConditionNotes = "bought back" }));

        var registered = again.Value.ShouldHaveSingleItem();
        registered.Reused.ShouldBeTrue();
        registered.UnitId.ShouldBe(first.Value[0].UnitId);
        var unit = (await UnitsAsync()).ShouldHaveSingleItem();
        unit.Status.ShouldBe(ProductUnitStatus.InStock);
        unit.Condition.ShouldBe(ProductUnitCondition.Used);
        unit.ConditionNotes.ShouldBe("bought back");
        unit.UnitCost.ShouldBe(40m);
        unit.SaleLineId.ShouldBeNull();
        unit.SoldAtUtc.ShouldBeNull();
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
        var movements = await MovementsAsync(seed.Tracked[0]);
        movements.Count.ShouldBe(3);
        movements.ShouldAllBe(movement => movement.ProductUnitId == unit.Id);
    }

    [Theory]
    [InlineData(ProductUnitStatus.ReturnedToSupplier)]
    [InlineData(ProductUnitStatus.WrittenOff)]
    public async Task A_piece_that_left_the_shop_can_be_registered_again(ProductUnitStatus status)
    {
        var seed = await SeedAsync();
        var first = await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));
        await LeaveAsync(seed.Branch, First, status);

        var again = await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        again.Value.ShouldHaveSingleItem().UnitId.ShouldBe(first.Value[0].UnitId);
        (await UnitsAsync()).ShouldHaveSingleItem().Status.ShouldBe(ProductUnitStatus.InStock);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
    }

    [Fact]
    public async Task A_returning_piece_can_come_into_another_branch_and_location()
    {
        var seed = await SeedAsync();
        var other = await AddBranchAsync("Other branch");
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));
        await SellAsync(seed.Branch, First);

        await RegisterAsync(Request(other, StockMovementType.PurchaseIn, StockLocation.Storage, Entry(seed.Tracked[0], First)));

        var unit = (await UnitsAsync()).ShouldHaveSingleItem();
        unit.BranchId.ShouldBe(other);
        unit.Location.ShouldBe(StockLocation.Storage);
        (await StorageAsync(seed.Tracked[0], other)).ShouldBe(1);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(0);
    }

    [Fact]
    public async Task A_returning_piece_keeps_its_second_number_unless_a_new_one_is_given()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: Second)));
        await SellAsync(seed.Branch, First);

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));

        (await UnitsAsync()).ShouldHaveSingleItem().Serial2.ShouldBe(Second);
    }

    [Fact]
    public async Task A_returning_piece_cannot_change_its_variant()
    {
        var seed = await SeedAsync(2);
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));
        await SellAsync(seed.Branch, First);

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[1], First)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).ShouldHaveSingleItem().Status.ShouldBe(ProductUnitStatus.Sold);
    }

    [Fact]
    public async Task A_returning_piece_whose_second_number_belongs_to_another_piece_is_refused()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First), Entry(seed.Tracked[0], Second)));
        await SellAsync(seed.Branch, First);

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: Second)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        (await UnitsAsync()).Single(unit => unit.Serial1 == First).Status.ShouldBe(ProductUnitStatus.Sold);
    }

    [Fact]
    public async Task A_refused_request_leaves_a_sold_record_as_it_was()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 100m), Entry(seed.Tracked[0], Second, 100m)));
        await SellAsync(seed.Branch, First);
        var goodsBefore = await GoodsAsync(seed.Tracked[0], seed.Branch);

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First, 1m),
            Entry(seed.Tracked[0], Second, 1m)));

        result.Error!.Code.ShouldBe("duplicate_serial");
        var sold = (await UnitsAsync()).Single(unit => unit.Serial1 == First);
        sold.Status.ShouldBe(ProductUnitStatus.Sold);
        sold.UnitCost.ShouldBe(100m);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(goodsBefore);
    }

    [Fact]
    public async Task A_new_piece_and_a_returning_piece_can_come_in_one_request()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, 100m)));
        await SellAsync(seed.Branch, First);

        var result = await RegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], Second, 300m),
            Entry(seed.Tracked[0], First, 100m)));

        result.Value.Select(item => item.Reused).ShouldBe(new[] { false, true });
        (await UnitsAsync()).Count.ShouldBe(2);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(2);
    }

    [Fact]
    public async Task A_variant_that_is_not_followed_by_serial_is_refused()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Plain, First)));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        (await UnitsAsync()).ShouldBeEmpty();
        (await GoodsAsync(seed.Plain, seed.Branch)).ShouldBe(0);
    }

    [Fact]
    public async Task One_variant_that_is_not_followed_by_serial_refuses_the_whole_request()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            Entry(seed.Tracked[0], First),
            Entry(seed.Plain, Second)));

        result.IsFailure.ShouldBeTrue();
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task A_missing_variant_or_branch_is_not_found()
    {
        var seed = await SeedAsync();

        var variant = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0] + 1000, First)));
        var branch = await TryRegisterAsync(Request(seed.Branch + 1000, Entry(seed.Tracked[0], First)));

        variant.Error!.Type.ShouldBe(ErrorType.NotFound);
        branch.Error!.Type.ShouldBe(ErrorType.NotFound);
        await NothingSavedAsync(seed);
    }

    [Theory]
    [InlineData(StockMovementType.SaleOut)]
    [InlineData(StockMovementType.AdjustmentIn)]
    [InlineData(StockMovementType.StocktakeIn)]
    [InlineData(StockMovementType.TransferIn)]
    [InlineData(StockMovementType.SaleReturnIn)]
    public async Task Only_a_purchase_or_an_opening_balance_registers_pieces(StockMovementType type)
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(seed.Branch, type, StockLocation.Goods, Entry(seed.Tracked[0], First)));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task An_unknown_location_is_refused()
    {
        var seed = await SeedAsync();

        var result = await TryRegisterAsync(Request(
            seed.Branch,
            StockMovementType.PurchaseIn,
            (StockLocation)9,
            Entry(seed.Tracked[0], First)));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(seed);
    }

    [Fact]
    public async Task A_request_needs_pieces_and_has_a_limit()
    {
        var seed = await SeedAsync();
        var many = Enumerable.Range(0, 501).Select(index => Entry(seed.Tracked[0], $"SN-{index}")).ToArray();
        var limit = Enumerable.Range(0, 500).Select(index => Entry(seed.Tracked[0], $"SN-{index}")).ToArray();

        var none = await TryRegisterAsync(Request(seed.Branch));
        var tooMany = await TryRegisterAsync(Request(seed.Branch, many));
        var atTheLimit = await TryRegisterAsync(Request(seed.Branch, limit));

        none.Error!.Type.ShouldBe(ErrorType.Validation);
        tooMany.Error!.Type.ShouldBe(ErrorType.Validation);
        atTheLimit.IsSuccess.ShouldBeTrue();
        (await UnitsAsync()).Count.ShouldBe(500);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(500);
    }

    [Fact]
    public async Task A_wrong_cost_condition_or_notes_are_refused()
    {
        var seed = await SeedAsync();
        var plain = Entry(seed.Tracked[0], First);

        var negative = await TryRegisterAsync(Request(seed.Branch, plain with { UnitCost = -1m }));
        var huge = await TryRegisterAsync(Request(seed.Branch, plain with { UnitCost = 2_000_000_000m }));
        var condition = await TryRegisterAsync(Request(seed.Branch, plain with { Condition = (ProductUnitCondition)9 }));
        var notes = await TryRegisterAsync(Request(seed.Branch, plain with { ConditionNotes = new string('x', 501) }));
        var free = await TryRegisterAsync(Request(seed.Branch, plain with { UnitCost = 0m }));

        foreach (var refused in new[] { negative, huge, condition, notes })
        {
            refused.Error!.Type.ShouldBe(ErrorType.Validation);
        }

        free.IsSuccess.ShouldBeTrue();
        (await UnitsAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_quantity_of_a_variant_always_equals_its_pieces_in_stock()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First), Entry(seed.Tracked[0], Second)));
        await RegisterAsync(Request(seed.Branch, StockMovementType.PurchaseIn, StockLocation.Storage, Entry(seed.Tracked[0], Third)));
        await SellAsync(seed.Branch, First);
        await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Second)));
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Fourth)));
        await SellAsync(seed.Branch, Fourth);

        var units = await UnitsAsync();
        var inGoods = units.Count(unit => unit.Status == ProductUnitStatus.InStock && unit.Location == StockLocation.Goods);
        var inStorage = units.Count(unit => unit.Status == ProductUnitStatus.InStock && unit.Location == StockLocation.Storage);

        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(inGoods);
        (await StorageAsync(seed.Tracked[0], seed.Branch)).ShouldBe(inStorage);
        inGoods.ShouldBe(2);
        inStorage.ShouldBe(1);
    }

    [Fact]
    public async Task Every_serial_in_the_shop_is_unique_after_many_requests()
    {
        var seed = await SeedAsync();

        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First, serial2: Second), Entry(seed.Tracked[0], Third)));
        await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Fourth, serial2: Second)));
        await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Fifth, serial2: Third)));
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Fifth)));

        var numbers = (await UnitsAsync())
            .SelectMany(unit => new[] { unit.Serial1, unit.Serial2 })
            .Where(number => number is not null)
            .ToList();

        numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count().ShouldBe(numbers.Count);
        (await UnitsAsync()).Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_frozen_count_refuses_the_request_and_saves_no_piece()
    {
        var seed = await SeedAsync();
        await RegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], First)));
        await OpenCountAsync(seed.Branch, seed.Tracked[0], StockLocation.Goods);

        var result = await TryRegisterAsync(Request(seed.Branch, Entry(seed.Tracked[0], Second)));

        result.Error!.Code.ShouldBe("stock_frozen_by_count");
        (await UnitsAsync()).ShouldHaveSingleItem().Serial1.ShouldBe(First);
        (await GoodsAsync(seed.Tracked[0], seed.Branch)).ShouldBe(1);
    }

    private static UnitEntry Entry(int variant, string serial1, decimal cost = 10m, string? serial2 = null) =>
        new(variant, serial1, serial2, ProductUnitCondition.New, cost);

    private static RegisterUnitsRequest Request(int branch, params UnitEntry[] units) =>
        new(branch, StockMovementType.PurchaseIn, StockLocation.Goods, units);

    private static RegisterUnitsRequest Request(
        int branch,
        StockMovementType type,
        StockLocation location,
        params UnitEntry[] units) =>
        new(branch, type, location, units);

    private async Task<Result<IReadOnlyList<RegisteredUnit>>> RegisterAsync(RegisterUnitsRequest request)
    {
        var result = await TryRegisterAsync(request);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result;
    }

    // Commits only what succeeded, as a caller would.
    private async Task<Result<IReadOnlyList<RegisteredUnit>>> TryRegisterAsync(RegisterUnitsRequest request)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<IProductUnitService>().RegisterAsync(request, Token);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    private async Task NothingSavedAsync(Seed seed)
    {
        (await UnitsAsync()).ShouldBeEmpty();

        foreach (var variant in seed.Tracked.Append(seed.Plain))
        {
            (await GoodsAsync(variant, seed.Branch)).ShouldBe(0);
            (await StorageAsync(variant, seed.Branch)).ShouldBe(0);
            (await MovementsAsync(variant)).ShouldBeEmpty();
        }
    }

    private async Task SellAsync(int branch, string serial) =>
        await LeaveAsync(branch, serial, ProductUnitStatus.Sold);

    // Takes the piece out the way a sale or a return to the supplier will.
    private async Task LeaveAsync(int branch, string serial, ProductUnitStatus status)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(item => item.Serial1 == serial, Token);
        var type = status == ProductUnitStatus.Sold
            ? StockMovementType.SaleOut
            : status == ProductUnitStatus.ReturnedToSupplier
                ? StockMovementType.PurchaseReturnOut
                : StockMovementType.AdjustmentOut;

        var moved = await scope.ServiceProvider.GetRequiredService<IStockService>().MoveAsync(
            new StockMoveRequest(branch, type, unit.Location, [new StockLine(unit.VariantId, 1) { Unit = unit }]),
            Token);
        moved.IsSuccess.ShouldBeTrue(moved.Error?.Message);

        unit.Status = status;

        if (status == ProductUnitStatus.Sold)
        {
            unit.SaleLineId = 5;
            unit.SoldAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        await context.SaveChangesAsync(Token);
        await transaction.CommitAsync(Token);
    }

    private async Task SetStatusAsync(string serial, ProductUnitStatus status)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(item => item.Serial1 == serial, Token);
        unit.Status = status;
        await context.SaveChangesAsync(Token);
    }

    private async Task OpenCountAsync(int branch, int variant, StockLocation location)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var count = new StockCount
        {
            BranchId = branch,
            Location = location,
            Number = "SC-000001",
            Scope = StockCountScope.Selected,
            Status = StockCountStatus.Counting,
            StartedById = 1,
        };
        count.Lines.Add(new StockCountLine { VariantId = variant });
        context.StockCounts.Add(count);
        await context.SaveChangesAsync(Token);
    }

    private async Task<List<ProductUnit>> UnitsAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.ProductUnits.IgnoreQueryFilters().AsNoTracking().OrderBy(unit => unit.Id).ToListAsync(Token);
    }

    private async Task<List<StockMovement>> MovementsAsync(int variant)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.StockMovements
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(movement => movement.VariantId == variant)
            .OrderBy(movement => movement.Id)
            .ToListAsync(Token);
    }

    private async Task<int> GoodsAsync(int variant, int branch)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.StockLevels
            .IgnoreQueryFilters()
            .Where(level => level.VariantId == variant && level.BranchId == branch)
            .Select(level => level.Quantity)
            .SingleOrDefaultAsync(Token);
    }

    private async Task<int> StorageAsync(int variant, int branch)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.StorageLevels
            .IgnoreQueryFilters()
            .Where(level => level.VariantId == variant && level.BranchId == branch)
            .Select(level => level.Quantity)
            .SingleOrDefaultAsync(Token);
    }

    private async Task<decimal?> BranchCostAsync(int variant, int branch)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.VariantBranchCosts
            .IgnoreQueryFilters()
            .Where(cost => cost.VariantId == variant && cost.BranchId == branch)
            .Select(cost => (decimal?)cost.AverageCost)
            .SingleOrDefaultAsync(Token);
    }

    private async Task<decimal?> CompanyCostAsync(int variant)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.VariantCosts
            .Where(cost => cost.VariantId == variant)
            .Select(cost => (decimal?)cost.AverageCost)
            .SingleOrDefaultAsync(Token);
    }

    private async Task<decimal?> LastPurchaseCostAsync(int variant)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.ProductVariants
            .Where(item => item.Id == variant)
            .Select(item => item.LastPurchaseCost)
            .SingleAsync(Token);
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

    private async Task<Seed> SeedAsync(int trackedCount = 1)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Units branch" };
        var products = new List<Product>();

        for (var index = 0; index <= trackedCount; index++)
        {
            var tracked = index < trackedCount;
            var name = tracked ? $"Phone {index}" : "Charger";
            var product = new Product
            {
                Name = name,
                SearchText = name.ToLowerInvariant(),
                IsSerialTracked = tracked,
            };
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

        var ids = products.Select(product => product.Variants.Single().Id).ToList();

        return new Seed(branch.Id, ids.Take(trackedCount).ToList(), ids[trackedCount]);
    }

    private sealed record Seed(int Branch, List<int> Tracked, int Plain);
}
