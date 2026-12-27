using System.Text.Json;
using Elmahata.Application.Imports;
using Elmahata.Domain.Imports;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The preview of a products file: what it finds, what it keeps and what it refuses.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ProductImportPreviewTests : ImportTestBase
{
    public ProductImportPreviewTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Formula_boundary_rejects_preview_without_persisting_a_batch()
    {
        await PrepareAsync();
        var file = Book(Row((Name, "Plain"), (Category, "Cases"), (Price, 10)));
        using var original = new MemoryStream(file);
        using var workbook = new ClosedXML.Excel.XLWorkbook(original);
        var sheet = workbook.Worksheet(ImportLimits.SheetName);
        sheet.Cell(2, ProductSheetColumns.All.ToList().IndexOf(Price) + 1).FormulaA1 = "1+2";
        using var modified = new MemoryStream();
        workbook.SaveAs(modified);

        var result = await PreviewAsync(modified.ToArray());
        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("formula_not_allowed");
        (await BatchesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_clean_file_is_kept_as_a_previewed_batch_with_its_rows()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        await AddBrandAsync("Acme");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Case X"), (Category, "Cases"), (Brand, "Acme"), (Price, 100), (Cost, 60), (Qty, 5), (Barcode, "B1"))));

        details.Report.TotalErrors.ShouldBe(0);
        details.Report.Summary.Rows.ShouldBe(1);
        details.Report.Summary.NewProducts.ShouldBe(1);
        details.Report.Summary.NewVariants.ShouldBe(1);
        details.Report.Summary.OpeningQuantity.ShouldBe(5);
        details.Report.Missing.Any.ShouldBeFalse();
        details.Batch.Status.ShouldBe(ImportStatus.Previewed);
        details.Batch.TotalRows.ShouldBe(1);
        details.Batch.ValidRows.ShouldBe(1);
        details.Batch.ErrorRows.ShouldBe(0);
        details.Batch.BranchId.ShouldBe(Main);
        var batch = (await BatchesAsync()).Single();
        batch.FileHash.Length.ShouldBe(64);
        batch.FileName.ShouldBe("products.xlsx");
        var document = JsonSerializer.Deserialize<ImportBatchDocument>(batch.ReportJson!)!;
        document.Rows.ShouldNotBeNull();
        document.Rows.Single().Name.ShouldBe("Case X");
    }

    [Fact]
    public async Task Preview_changes_nothing_in_the_catalog_or_the_stock()
    {
        await PrepareAsync();

        await PreviewOkAsync(Book(
            Row((Name, "Case X"), (Category, "New category"), (Price, 100), (Cost, 60), (Qty, 5))));

        (await ReadAsync(context => Task.FromResult(context.Products.Count()))).ShouldBe(0);
        (await ReadAsync(context => Task.FromResult(context.Categories.Count()))).ShouldBe(0);
        (await MovementCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Names_that_do_not_exist_are_listed_as_missing_once_each()
    {
        await PrepareAsync();

        var details = await PreviewOkAsync(Book(
            Row((Name, "A"), (Category, "Cases"), (Brand, "Acme"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 10)),
            Row((Name, "A"), (Category, "Cases"), (Brand, "Acme"), ("Attr1", "Color"), ("Value1", "Blue"), (Price, 10)),
            Row((Name, "B"), (Category, "cases"), (Brand, "ACME"), (Price, 10))));

        var missing = details.Report.Missing;
        missing.Categories.Count.ShouldBe(1);
        missing.Brands.Count.ShouldBe(1);
        missing.Attributes.ShouldBe(new[] { "Color" });
        missing.Values.Select(value => value.Value).OrderBy(value => value).ToArray().ShouldBe(new[] { "Blue", "Red" });
        details.Report.TotalErrors.ShouldBe(0);
    }

    [Fact]
    public async Task Rows_of_one_name_category_and_brand_make_one_product_with_a_variant_each()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 10)),
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Blue"), (Price, 12))));

        details.Report.Summary.NewProducts.ShouldBe(1);
        details.Report.Summary.NewVariants.ShouldBe(2);
        details.Report.TotalErrors.ShouldBe(0);
    }

    [Fact]
    public async Task The_same_variant_written_twice_is_an_error()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 10)),
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "red"), (Price, 10))));

        Has(details.Report.Errors, 3, Name).ShouldBeTrue();
        details.Batch.ErrorRows.ShouldBe(1);
        details.Batch.ValidRows.ShouldBe(1);
    }

    [Fact]
    public async Task Rows_of_one_product_must_use_the_same_attributes()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 10)),
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Size"), ("Value1", "L"), (Price, 10))));

        Has(details.Report.Errors, 3, "Attributes").ShouldBeTrue();
    }

    [Fact]
    public async Task Required_values_and_limits_are_checked_per_row()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var details = await PreviewOkAsync(Book(
            Row((Category, "Cases"), (Price, 10)),
            Row((Name, "NoCategory"), (Price, 10)),
            Row((Name, new string('x', 201)), (Category, "Cases"), (Price, 10)),
            Row((Name, "NoPrice"), (Category, "Cases")),
            Row((Name, "MinAbovePrice"), (Category, "Cases"), (Price, 10), (MinPrice, 20)),
            Row((Name, "NoCost"), (Category, "Cases"), (Price, 10), (Qty, 3)),
            Row((Name, "NegativeQty"), (Category, "Cases"), (Price, 10), (Qty, -1), (Cost, 1))));

        Has(details.Report.Errors, 2, Name).ShouldBeTrue();
        Has(details.Report.Errors, 3, Category).ShouldBeTrue();
        Has(details.Report.Errors, 4, Name).ShouldBeTrue();
        Has(details.Report.Errors, 5, Price).ShouldBeTrue();
        Has(details.Report.Errors, 6, MinPrice).ShouldBeTrue();
        Has(details.Report.Errors, 7, Cost).ShouldBeTrue();
        Has(details.Report.Errors, 8, Qty).ShouldBeTrue();
        details.Batch.ErrorRows.ShouldBe(7);
    }

    [Fact]
    public async Task A_file_with_errors_is_kept_without_its_rows_so_it_cannot_be_applied()
    {
        await PrepareAsync();

        var details = await PreviewOkAsync(Book(Row((Name, "NoCategory"), (Price, 10))));

        details.Batch.Status.ShouldBe(ImportStatus.Previewed);
        details.Batch.ErrorRows.ShouldBe(1);
        var document = JsonSerializer.Deserialize<ImportBatchDocument>((await BatchesAsync()).Single().ReportJson!)!;
        document.Rows.ShouldBeNull();
        document.Report.TotalErrors.ShouldBe(1);
    }

    [Fact]
    public async Task A_variant_without_a_barcode_is_only_a_warning()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var details = await PreviewOkAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));

        details.Report.TotalErrors.ShouldBe(0);
        Has(details.Report.Warnings, 2, Barcode).ShouldBeTrue();
    }

    [Fact]
    public async Task One_code_for_two_variants_in_the_file_is_an_error()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var details = await PreviewOkAsync(Book(
            Row((Name, "A"), (Category, "Cases"), (Price, 10), (Barcode, "B1")),
            Row((Name, "B"), (Category, "Cases"), (Price, 10), (Barcode, "b1"))));

        Has(details.Report.Errors, 3, Barcode).ShouldBeTrue();
    }

    [Fact]
    public async Task A_code_of_an_existing_variant_updates_it_and_ignores_the_quantity()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Cases");
        var variant = await AddVariantAsync("Old case", category);
        await AddCodeAsync(variant, "B1");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Old case"), (Category, "Cases"), (Price, 99), (Barcode, "B1"), (Qty, 4), (Cost, 5))));

        details.Report.TotalErrors.ShouldBe(0);
        details.Report.Summary.UpdatedProducts.ShouldBe(1);
        details.Report.Summary.UpdatedVariants.ShouldBe(1);
        details.Report.Summary.NewVariants.ShouldBe(0);
        details.Report.Summary.OpeningQuantity.ShouldBe(0);
        Has(details.Report.Warnings, 2, Qty).ShouldBeTrue();
    }

    [Fact]
    public async Task An_existing_product_with_serial_tracking_does_not_take_rows_without_serials()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Phones");
        var variant = await AddVariantAsync("Phone", category, serialTracked: true);
        await AddCodeAsync(variant, "B1");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Phone"), (Category, "Phones"), (Price, 99), (Barcode, "B1"))));

        details.Report.TotalErrors.ShouldBe(1);
    }

    [Fact]
    public async Task An_existing_product_does_not_take_attributes_it_does_not_have()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Cases");
        var variant = await AddVariantAsync("Case", category);
        await AddCodeAsync(variant, "B1");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), ("Attr1", "Color"), ("Value1", "Red"), (Price, 9), (Barcode, "B1"))));

        details.Report.TotalErrors.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Rows_with_serial_numbers_make_one_variant_with_a_piece_each()
    {
        await PrepareAsync();
        await AddCategoryAsync("Phones");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5000), (Cost, 4000), (Barcode, "P1"), (Imei1, "350000000000014")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5000), (Cost, 4100), (Barcode, "P1"), (Imei1, "SN-2"), (Imei2, "SN-3"))));

        details.Report.TotalErrors.ShouldBe(0);
        details.Report.Summary.NewVariants.ShouldBe(1);
        details.Report.Summary.Units.ShouldBe(2);
        details.Report.Summary.OpeningQuantity.ShouldBe(0);
    }

    [Fact]
    public async Task Rows_of_one_serial_variant_must_agree_on_the_price()
    {
        await PrepareAsync();
        await AddCategoryAsync("Phones");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5000), (Cost, 4000), (Imei1, "SN-1")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 5100), (Cost, 4000), (Imei1, "SN-2"))));

        Has(details.Report.Errors, 3, Price).ShouldBeTrue();
    }

    [Fact]
    public async Task A_serial_number_is_checked_in_the_file_and_in_the_system()
    {
        await PrepareAsync();
        var category = await AddCategoryAsync("Phones");
        var variant = await AddVariantAsync("Other phone", category, serialTracked: true);
        await RegisterUnitsAsync(Main, variant, StockLocation.Goods, "SN-OLD");

        var details = await PreviewOkAsync(Book(
            Row((Name, "Phone"), (Category, "Phones"), (Price, 1), (Cost, 1), (Imei1, "SN-1")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 1), (Cost, 1), (Imei1, "sn-1")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 1), (Cost, 1), (Imei1, "SN-OLD")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 1), (Cost, 1), (Imei1, "350000000000015")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 1), (Cost, 1), (Imei2, "SN-9")),
            Row((Name, "Phone"), (Category, "Phones"), (Price, 1), (Imei1, "SN-5"))));

        Has(details.Report.Errors, 3, Imei1).ShouldBeTrue();
        Has(details.Report.Errors, 4, Imei1).ShouldBeTrue();
        Has(details.Report.Errors, 5, Imei1).ShouldBeTrue();
        Has(details.Report.Errors, 6, Imei2).ShouldBeTrue();
        Has(details.Report.Errors, 7, Cost).ShouldBeTrue();
        Has(details.Report.Errors, 2, Imei1).ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_that_is_not_excel_is_refused_and_nothing_is_kept()
    {
        await PrepareAsync();

        var result = await PreviewAsync([1, 2, 3]);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("file_not_excel");
        (await BatchesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_refused()
    {
        await PrepareAsync();

        var result = await PreviewAsync(new byte[ImportLimits.MaxFileBytes + 1]);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("file_too_large");
        (await BatchesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_was_already_applied_to_the_branch_is_refused_but_a_previewed_one_is_not()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var file = Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10)));

        (await PreviewAsync(file)).IsSuccess.ShouldBeTrue();
        (await PreviewAsync(file)).IsSuccess.ShouldBeTrue();
        var first = (await BatchesAsync()).First();
        await SetStatusAsync(first.Id, ImportStatus.Applied);

        var again = await PreviewAsync(file);

        again.IsFailure.ShouldBeTrue();
        again.Error.Code.ShouldBe("import_already_applied");
    }

    [Fact]
    public async Task The_applied_file_of_another_branch_does_not_stop_this_branch()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddCategoryAsync("Cases");
        var file = Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10)));
        var inOther = await PreviewAsync(file, branch: other);
        await SetStatusAsync(inOther.Value.Batch.Id, ImportStatus.Applied);

        var inMain = await PreviewAsync(file);

        inMain.IsSuccess.ShouldBeTrue();
        inMain.Value.Batch.BranchId.ShouldBe(Main);
    }

    [Fact]
    public async Task The_file_name_is_cut_to_its_name_without_a_path()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");

        var result = await PreviewAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))), "temp/jan.xlsx");

        result.Value.Batch.FileName.ShouldBe("jan.xlsx");
    }

    [Fact]
    public async Task The_lists_of_problems_stop_at_a_thousand_but_the_totals_do_not()
    {
        await PrepareAsync();
        var rows = Enumerable.Range(0, 1200).Select(index => Row((Name, "P" + index))).ToArray();

        var details = await PreviewOkAsync(Book(rows));

        details.Report.Errors.Count.ShouldBe(1000);
        details.Report.TotalErrors.ShouldBe(1200);
        details.Batch.ErrorRows.ShouldBe(1200);
    }

    private Task SetStatusAsync(long id, ImportStatus status) =>
        ReadAsync(async context =>
        {
            var batch = context.ImportBatches.IgnoreQueryFilters().Single(item => item.Id == id);
            batch.Status = status;
            await context.SaveChangesAsync(Token);

            return 0;
        });
}
