using System.Text.Json;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Imports;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Applying a previewed file: what it creates, what it refuses and what it leaves alone.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ProductImportApplyTests : ImportTestBase
{
    public ProductImportApplyTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task A_new_product_is_created_with_its_variants_codes_and_opening_stock()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        await AddBrandAsync("Acme");
        await AddAttributeAsync("Color", "Red", "Blue");
        var reviewed = await PreviewIdAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), (Brand, "Acme"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 100), (Cost, 60), (Qty, 5), (Barcode, "B1"), (ProductSheetColumns.OtherCodes, "X1;X2"), (ProductSheetColumns.WarrantyMonths, 2)),
            Row((Name, "Case"), (Category, "Cases"), (Brand, "Acme"), ("Attr1", "Color"), ("Value1", "Blue"), (Price, 110), (MinPrice, 90), (Cost, 65), (Qty, 3), (Barcode, "B2")),
            Row((Name, "Other"), (Category, "Cases"), (Price, 5))));

        var result = await ApplyOkAsync(reviewed);

        result.Batch.Status.ShouldBe(ImportStatus.Applied);
        result.Batch.AppliedById.ShouldBe(OwnerId);
        result.Summary.NewProducts.ShouldBe(2);
        result.Summary.NewVariants.ShouldBe(3);
        var variants = await VariantsAsync();
        variants.Count.ShouldBe(3);
        var red = variants.Single(item => item.DisplayName == "Case - Red");
        var blue = variants.Single(item => item.DisplayName == "Case - Blue");
        red.IsDefault.ShouldBeTrue();
        blue.IsDefault.ShouldBeFalse();
        red.SalePrice.ShouldBe(100m);
        red.MinSalePrice.ShouldBe(100m);
        blue.MinSalePrice.ShouldBe(90m);
        (await GoodsAsync(red.Id, Main)).ShouldBe(5);
        (await GoodsAsync(blue.Id, Main)).ShouldBe(3);
        var movements = await MovementsAsync(red.Id, StockMovementType.OpeningBalance);
        movements.Single().ImportBatchId.ShouldBe(reviewed);
        movements.Single().UnitCost.ShouldBe(60m);
        var codes = await CodesAsync(red.Id);
        codes.Single(code => code.IsPrimary).Code.ShouldBe("B1");
        codes.Select(code => code.Code).OrderBy(code => code).ToArray().ShouldBe(new[] { "B1", "X1", "X2" });
        var product = await ReadAsync(context => context.Products.IgnoreQueryFilters().SingleAsync(item => item.Name == "Case", Token));
        product.WarrantyDays.ShouldBe(60);
        product.IsSerialTracked.ShouldBeFalse();
    }

    [Fact]
    public async Task The_batch_is_marked_applied_and_keeps_no_rows()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = await PreviewIdAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));

        await ApplyOkAsync(id);

        var batch = (await BatchesAsync()).Single();
        batch.Status.ShouldBe(ImportStatus.Applied);
        batch.AppliedAtUtc.ShouldNotBeNull();
        var document = JsonSerializer.Deserialize<ImportBatchDocument>(batch.ReportJson!)!;
        document.Rows.ShouldBeNull();
        document.Report.Summary.NewVariants.ShouldBe(1);
    }

    [Fact]
    public async Task A_variant_without_a_code_gets_an_internal_one_and_each_gets_its_own()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = await PreviewIdAsync(Book(
            Row((Name, "A"), (Category, "Cases"), (Price, 10)),
            Row((Name, "B"), (Category, "Cases"), (Price, 10))));

        await ApplyOkAsync(id);

        var codes = new List<ProductCode>();

        foreach (var variant in await VariantsAsync())
        {
            codes.Add((await CodesAsync(variant.Id)).Single());
        }

        codes.Count.ShouldBe(2);
        codes.ShouldAllBe(code => code.Code.StartsWith("EK", StringComparison.Ordinal) && code.Code.Length == 10 && code.IsPrimary);
        codes.Select(code => code.Code).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Names_that_do_not_exist_stop_the_apply_unless_createMissing_is_true()
    {
        await PrepareAsync();
        var id = await PreviewIdAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), (Brand, "Acme"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 10), (Barcode, "B1"))));

        var refused = await ApplyAsync(id, createMissing: false);

        refused.IsFailure.ShouldBeTrue();
        refused.Error.Code.ShouldBe("import_has_missing");
        (await ReadAsync(context => Task.FromResult(context.Categories.Count()))).ShouldBe(0);
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(0);
        (await BatchesAsync()).Single().Status.ShouldBe(ImportStatus.Previewed);

        var applied = await ApplyOkAsync(id, createMissing: true);

        applied.Created.Categories.ShouldBe(new[] { "Cases" });
        applied.Created.Brands.ShouldBe(new[] { "Acme" });
        applied.Created.Attributes.ShouldBe(new[] { "Color" });
        applied.Created.Values.Single().Value.ShouldBe("Red");
        var category = await ReadAsync(context => context.Categories.SingleAsync(Token));
        category.Path.ShouldBe($"/{Text(category.Id)}/");
        category.ParentId.ShouldBeNull();
        (await VariantsAsync()).Single().DisplayName.ShouldBe("Case - Red");
    }

    [Fact]
    public async Task An_existing_variant_is_updated_and_its_stock_is_left_alone()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Cases");
        var variant = await AddVariantAsync("Old case", category);
        await AddCodeAsync(variant, "B1");
        await StockAsync(Main, variant, goods: 7);
        var id = await PreviewIdAsync(Book(
            Row((Name, "Old case"), (Category, "Cases"), (Price, 99), (MinPrice, 80), (Barcode, "B1"), (ProductSheetColumns.OtherCodes, "NEW1"), (Qty, 4), (Cost, 5))));

        var result = await ApplyOkAsync(id);

        result.Summary.UpdatedVariants.ShouldBe(1);
        var current = (await VariantsAsync()).Single();
        current.SalePrice.ShouldBe(99m);
        current.MinSalePrice.ShouldBe(80m);
        (await GoodsAsync(variant, Main)).ShouldBe(7);
        (await CodesAsync(variant)).Select(code => code.Code).OrderBy(code => code).ToArray().ShouldBe(new[] { "B1", "NEW1" });
        (await CodesAsync(variant)).Single(code => code.Code == "NEW1").IsPrimary.ShouldBeFalse();
        (await MovementsAsync(variant, StockMovementType.OpeningBalance)).ShouldAllBe(movement => movement.ImportBatchId == null);
    }

    [Fact]
    public async Task A_lower_price_pulls_the_minimum_down_with_it()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Cases");
        var variant = await AddVariantAsync("Case", category);
        await AddCodeAsync(variant, "B1");
        var id = await PreviewIdAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 3), (Barcode, "B1"))));

        await ApplyOkAsync(id);

        var current = (await VariantsAsync()).Single();
        current.SalePrice.ShouldBe(3m);
        current.MinSalePrice.ShouldBe(3m);
    }

    [Fact]
    public async Task A_new_variant_of_an_existing_product_is_added_without_becoming_the_default()
    {
        await PrepareAsync();
        await AddAttributeAsync("Color", "Red", "Blue");
        var category = await AddCategoryAsync("Cases");
        var first = await PreviewIdAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 10), (Barcode, "R1"))));
        await ApplyOkAsync(first);
        var second = await PreviewIdAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 12), (Barcode, "R1")),
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Blue"), (Price, 11), (Barcode, "BL1"), (Cost, 4), (Qty, 2))));

        var result = await ApplyOkAsync(second);

        result.Summary.UpdatedProducts.ShouldBe(1);
        result.Summary.NewVariants.ShouldBe(1);
        result.Summary.UpdatedVariants.ShouldBe(1);
        var variants = await VariantsAsync();
        variants.Count.ShouldBe(2);
        variants.Single(item => item.DisplayName == "Case - Red").SalePrice.ShouldBe(12m);
        variants.Single(item => item.DisplayName == "Case - Blue").IsDefault.ShouldBeFalse();
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(1);
        category.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Serial_rows_register_their_pieces_with_the_batch_and_raise_the_quantity()
    {
        await PrepareAsync();
        await AddCategoryAsync("Phones");
        var id = await PreviewIdAsync(Book(
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5000), (Cost, 4000), (Barcode, "P1"), (Imei1, "350000000000014")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5000), (Cost, 4100), (Barcode, "P1"), (Imei1, "SN-2"), (Imei2, "SN-3"), (ProductSheetColumns.Condition, "Used"))));

        var result = await ApplyOkAsync(id);

        result.Summary.Units.ShouldBe(2);
        var variant = (await VariantsAsync()).Single();
        (await GoodsAsync(variant.Id, Main)).ShouldBe(2);
        var product = await ReadAsync(context => context.Products.IgnoreQueryFilters().SingleAsync(Token));
        product.IsSerialTracked.ShouldBeTrue();
        var movements = await MovementsAsync(variant.Id, StockMovementType.OpeningBalance);
        movements.Count.ShouldBe(2);
        movements.ShouldAllBe(movement => movement.ImportBatchId == id);
        (await UnitAsync("SN-2")).Serial2.ShouldBe("SN-3");
        (await UnitAsync("SN-2")).UnitCost.ShouldBe(4100m);
        (await UnitAsync("SN-2")).Condition.ShouldBe(ProductUnitCondition.Used);
        (await UnitAsync("350000000000014")).Condition.ShouldBe(ProductUnitCondition.New);
    }

    [Fact]
    public async Task A_file_cannot_be_applied_twice()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var file = Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10), (Barcode, "B1")));
        var id = await PreviewIdAsync(file);
        await ApplyOkAsync(id);

        var again = await ApplyAsync(id);
        var preview = await PreviewAsync(file);

        again.Error!.Code.ShouldBe("import_already_applied");
        preview.Error!.Code.ShouldBe("import_already_applied");
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(1);
    }

    [Fact]
    public async Task A_batch_with_errors_cannot_be_applied()
    {
        await PrepareAsync();
        var id = (await PreviewOkAsync(Book(Row((Name, "NoCategory"), (Price, 10))))).Batch.Id;

        var result = await ApplyAsync(id);

        result.Error!.Code.ShouldBe("import_has_errors");
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(0);
    }

    [Fact]
    public async Task A_batch_that_is_not_previewed_is_refused()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = await PreviewIdAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));
        await ReadAsync(async context =>
        {
            (await context.ImportBatches.IgnoreQueryFilters().SingleAsync(Token)).Status = ImportStatus.Discarded;
            await context.SaveChangesAsync(Token);

            return 0;
        });

        var result = await ApplyAsync(id);

        result.Error!.Code.ShouldBe("import_not_previewed");
    }

    [Fact]
    public async Task A_batch_that_does_not_exist_is_not_found()
    {
        await PrepareAsync();

        var result = await ApplyAsync(999_999);

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.NotFound);
    }

    [Fact]
    public async Task A_change_after_the_preview_stops_the_apply_and_leaves_nothing_behind()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Phones");
        var id = await PreviewIdAsync(Book(
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5000), (Cost, 4000), (Imei1, "SN-1")),
            Row((Name, "Tablet"), (Category, "Phones"), (Price, 10))));
        var other = await AddVariantAsync("Other", category, serialTracked: true);
        await RegisterUnitsAsync(Main, other, StockLocation.Goods, "SN-1");

        var result = await ApplyAsync(id);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("import_changed");
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(1);
        (await BatchesAsync()).Single().Status.ShouldBe(ImportStatus.Previewed);
    }

    [Fact]
    public async Task Staff_of_another_branch_cannot_apply_a_batch_of_this_one()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddCategoryAsync("Cases");
        var id = await PreviewIdAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));
        var staff = await AddBranchStaffAsync(other, "Imports.Run");
        SignInBranchStaff(staff.Id, other);

        var result = await ApplyAsync(id);

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(0);
    }

    [Fact]
    public async Task The_stock_goes_to_the_branch_of_the_batch()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddCategoryAsync("Cases");
        var preview = await PreviewAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10), (Cost, 2), (Qty, 6))), branch: other);

        await ApplyOkAsync(preview.Value.Batch.Id);

        var variant = (await VariantsAsync()).Single();
        (await GoodsAsync(variant.Id, other)).ShouldBe(6);
        (await GoodsAsync(variant.Id, Main)).ShouldBe(0);
    }

    [Fact]
    public async Task Applying_is_logged_once_for_the_batch()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = await PreviewIdAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));

        await ApplyOkAsync(id);

        var logged = await ReadAsync(context => context.ActivityLogs
            .Where(entry => entry.Action == "Import.Applied")
            .ToListAsync(Token));
        logged.Count.ShouldBe(1);
        logged[0].EntityType.ShouldBe("ImportBatch");
        logged[0].EntityId.ShouldBe(Text(id));
    }

    [Fact]
    public async Task Without_a_transaction_the_apply_refuses_to_run()
    {
        await PrepareAsync();
        await using var scope = CreateScope();

        await Should.ThrowAsync<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<ProductImportApplyService>().ApplyAsync(1, false, Token));
    }

    [Fact]
    public async Task Two_applies_of_one_batch_at_once_create_it_only_once()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = await PreviewIdAsync(Book(
            Row((Name, "A"), (Category, "Cases"), (Price, 10), (Cost, 3), (Qty, 4), (Barcode, "B1")),
            Row((Name, "B"), (Category, "Cases"), (Price, 10), (Barcode, "B2"))));

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => TryApplyAsync(id))));

        outcomes.Count(outcome => outcome).ShouldBe(1);
        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(2);
        (await BatchesAsync()).Single().Status.ShouldBe(ImportStatus.Applied);
        (await ReadAsync(context => context.StockMovements.IgnoreQueryFilters().CountAsync(Token))).ShouldBe(1);
    }

    private async Task<long> PreviewIdAsync(byte[] file) => (await PreviewOkAsync(file)).Batch.Id;

    private async Task<Result<ImportApplyResult>> ApplyAsync(long id, bool createMissing = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<ProductImportApplyService>()
            .ApplyAsync(id, createMissing, Token);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }
        else
        {
            await transaction.RollbackAsync(Token);
        }

        return result;
    }

    private async Task<ImportApplyResult> ApplyOkAsync(long id, bool createMissing = false)
    {
        var result = await ApplyAsync(id, createMissing);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }

    // A refused or conflicting apply is a normal answer here, whichever way it is refused.
    private async Task<bool> TryApplyAsync(long id)
    {
        try
        {
            return (await ApplyAsync(id)).IsSuccess;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    private Task<List<ProductVariant>> VariantsAsync() =>
        ReadAsync(context => context.ProductVariants.IgnoreQueryFilters().OrderBy(variant => variant.Id).ToListAsync(Token));

    private Task<List<ProductCode>> CodesAsync(int variant) =>
        ReadAsync(context => context.ProductCodes.IgnoreQueryFilters().Where(code => code.VariantId == variant).ToListAsync(Token));

    private async Task AddAttributeAsync(string name, params string[] values)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var attribute = new VariantAttribute { Name = name };

        foreach (var value in values)
        {
            attribute.Values.Add(new VariantAttributeValue { Value = value, SearchText = SearchNormalizer.Normalize(value) });
        }

        context.VariantAttributes.Add(attribute);
        await context.SaveChangesAsync(Token);
    }
}
