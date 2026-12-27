using System.IO.Compression;
using ClosedXML.Excel;
using Elmahata.Application.Imports;
using Elmahata.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Reading the products file: its shape, its limits and how each cell is turned into a value.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ProductSheetReaderTests : CatalogTestBase
{
    private const string Name = ProductSheetColumns.Name;

    public ProductSheetReaderTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public void Formula_boundary_rejects_formula_headers()
    {
        var result = Read(Book(sheet => sheet.Cell(1, 1).FormulaA1 = "\"Name\""));
        result.Failure!.Code.ShouldBe("formula_not_allowed");
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public void Formula_boundary_rejects_formula_cells_without_partial_rows()
    {
        var result = Read(Book(sheet =>
        {
            Fill(sheet, 2, (Name, "Good"));
            sheet.Cell(3, ColumnOf(sheet, ProductSheetColumns.Price)).FormulaA1 = "1+2";
        }));
        result.Failure!.Code.ShouldBe("formula_not_allowed");
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public void Formula_boundary_preserves_literal_text_and_ignores_extra_columns()
    {
        var headers = ProductSheetColumns.All.Append("Notes").ToArray();
        var result = Read(Book(sheet =>
        {
            Fill(sheet, 2, (Name, "=1+2"), (ProductSheetColumns.Price, 10));
            sheet.Cell(2, headers.Length).FormulaA1 = "1+2";
        }, headers));
        result.IsFailure.ShouldBeFalse();
        result.Problems.ShouldBeEmpty();
        result.Rows.Single().Name.ShouldBe("=1+2");
        result.Rows.Single().Price.ShouldBe(10m);
    }

    [Fact]
    public void A_full_row_is_read_with_all_its_values()
    {
        var result = Read(Book(sheet => Fill(
            sheet,
            2,
            (Name, "Case X"),
            (ProductSheetColumns.Category, "Cases"),
            (ProductSheetColumns.Brand, "Acme"),
            ("Attr1", "Color"),
            ("Value1", "Red"),
            ("Attr2", "Size"),
            ("Value2", "L"),
            (ProductSheetColumns.Barcode, "6221234567890"),
            (ProductSheetColumns.OtherCodes, "A1; B2, a1 ،C3"),
            (ProductSheetColumns.Price, "150.5"),
            (ProductSheetColumns.MinPrice, 120),
            (ProductSheetColumns.Cost, "90"),
            (ProductSheetColumns.Quantity, 12),
            (ProductSheetColumns.ReorderLevel, "3"),
            (ProductSheetColumns.WarrantyMonths, 6),
            (ProductSheetColumns.Imei1, "350000000000006"),
            (ProductSheetColumns.Imei2, "350000000000014"),
            (ProductSheetColumns.Condition, "Used"))));

        result.IsFailure.ShouldBeFalse();
        result.Problems.ShouldBeEmpty();
        var row = result.Rows.Single();
        row.RowNumber.ShouldBe(2);
        row.Name.ShouldBe("Case X");
        row.Category.ShouldBe("Cases");
        row.Brand.ShouldBe("Acme");
        row.Attributes.Select(item => (item.Name, item.Value)).ShouldBe(new[] { ("Color", "Red"), ("Size", "L") });
        row.Barcode.ShouldBe("6221234567890");
        row.OtherCodes.ShouldBe(new[] { "A1", "B2", "C3" });
        row.Price.ShouldBe(150.5m);
        row.MinPrice.ShouldBe(120m);
        row.Cost.ShouldBe(90m);
        row.Quantity.ShouldBe(12);
        row.ReorderLevel.ShouldBe(3);
        row.WarrantyMonths.ShouldBe(6);
        row.Imei1.ShouldBe("350000000000006");
        row.Imei2.ShouldBe("350000000000014");
        row.Condition.ShouldBe(SheetCondition.Used);
    }

    [Fact]
    public void A_number_cell_keeps_all_its_digits_as_text()
    {
        var result = Read(Book(sheet => Fill(
            sheet,
            2,
            (Name, "Phone"),
            (ProductSheetColumns.Barcode, 6221234567890d),
            (ProductSheetColumns.Imei1, 350000000000006d),
            (ProductSheetColumns.Price, 0.1d),
            (ProductSheetColumns.Quantity, 5d))));

        var row = result.Rows.Single();
        row.Barcode.ShouldBe("6221234567890");
        row.Imei1.ShouldBe("350000000000006");
        row.Price.ShouldBe(0.1m);
        row.Quantity.ShouldBe(5);
        result.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Arabic_digits_and_the_arabic_decimal_point_are_numbers()
    {
        var result = Read(Book(sheet => Fill(
            sheet,
            2,
            (Name, "Cable"),
            (ProductSheetColumns.Price, "١٢٫٥"),
            (ProductSheetColumns.Cost, "۱۰"),
            (ProductSheetColumns.Quantity, "٣"))));

        var row = result.Rows.Single();
        row.Price.ShouldBe(12.5m);
        row.Cost.ShouldBe(10m);
        row.Quantity.ShouldBe(3);
        result.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Empty_rows_are_skipped_and_the_rows_keep_their_place_in_the_file()
    {
        var result = Read(Book(sheet =>
        {
            Fill(sheet, 2, (Name, "First"));
            Fill(sheet, 5, (Name, "Second"));
            sheet.Cell(7, 1).Value = "   ";
        }));

        result.Rows.Select(row => row.RowNumber).ShouldBe(new[] { 2, 5 });
        result.Rows.Select(row => row.Name).ShouldBe(new[] { "First", "Second" });
    }

    [Fact]
    public void The_columns_can_come_in_any_order_with_any_case_and_extra_columns_are_ignored()
    {
        var headers = ProductSheetColumns.All
            .Reverse()
            .Select(column => " " + column.ToUpperInvariant() + " ")
            .Append("Notes")
            .ToList();

        var result = Read(Book(
            sheet =>
            {
                Fill(sheet, 2, (Name, "Case"), (ProductSheetColumns.Quantity, 4));
                sheet.Cell(2, headers.Count).Value = "ignored";
            },
            headers: headers));

        result.IsFailure.ShouldBeFalse();
        var row = result.Rows.Single();
        row.Name.ShouldBe("Case");
        row.Quantity.ShouldBe(4);
    }

    [Fact]
    public void A_file_without_all_the_columns_is_refused_with_their_names()
    {
        var headers = ProductSheetColumns.All
            .Where(column => column is not ProductSheetColumns.Quantity and not ProductSheetColumns.Cost)
            .ToList();

        var result = Read(Book(_ => { }, headers: headers));

        result.IsFailure.ShouldBeTrue();
        result.Failure!.Code.ShouldBe("missing_columns");
        result.Failure.Message.ShouldContain("Qty");
        result.Failure.Message.ShouldContain("Cost");
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public void A_column_that_comes_twice_is_refused()
    {
        var headers = ProductSheetColumns.All.Append("name").ToList();

        var result = Read(Book(_ => { }, headers: headers));

        result.Failure.ShouldNotBeNull();
        result.Failure.Code.ShouldBe("duplicate_columns");
    }

    [Fact]
    public void A_file_that_is_not_excel_is_refused()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("hello.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("not a workbook");
        }

        Read([]).Failure!.Code.ShouldBe("file_not_excel");
        Read("name,price\nx,1"u8.ToArray()).Failure!.Code.ShouldBe("file_not_excel");
        Read(zip.ToArray()).Failure!.Code.ShouldBeOneOf("file_not_excel", "no_sheet");
    }

    [Fact]
    public void A_file_over_the_size_limit_is_refused_without_opening_it()
    {
        var result = Read(new byte[ImportLimits.MaxFileBytes + 1]);

        result.Failure.ShouldNotBeNull();
        result.Failure.Code.ShouldBe("file_too_large");
    }

    [Fact]
    public void The_limit_of_rows_is_20000()
    {
        var atLimit = Read(Book(sheet => FillNames(sheet, ImportLimits.MaxRows)));
        var over = Read(Book(sheet => FillNames(sheet, ImportLimits.MaxRows + 1)));

        atLimit.IsFailure.ShouldBeFalse();
        atLimit.Rows.Count.ShouldBe(ImportLimits.MaxRows);
        over.Failure.ShouldNotBeNull();
        over.Failure.Code.ShouldBe("too_many_rows");
    }

    [Fact]
    public void An_attribute_needs_its_value_and_the_value_its_attribute()
    {
        var result = Read(Book(sheet =>
        {
            Fill(sheet, 2, (Name, "A"), ("Attr1", "Color"), ("Value1", string.Empty), ("Attr2", "Size"), ("Value2", "L"));
            Fill(sheet, 3, (Name, "B"), ("Value3", "Red"));
        }));

        result.Rows.Count.ShouldBe(2);
        result.Rows[0].Attributes.Select(item => item.Name).ShouldBe(new[] { "Size" });
        result.Problems.Select(problem => (problem.Row, problem.Column)).ShouldBe(new[] { (2, "Value1"), (3, "Attr3") });
    }

    [Fact]
    public void All_six_pairs_of_attributes_are_read()
    {
        var cells = new List<(string, object)> { (Name, "Phone") };

        for (var pair = 1; pair <= ProductSheetColumns.AttributePairs; pair++)
        {
            cells.Add((ProductSheetColumns.AttributeName(pair), "Attr " + pair));
            cells.Add((ProductSheetColumns.AttributeValue(pair), "Value " + pair));
        }

        var result = Read(Book(sheet => Fill(sheet, 2, [.. cells])));

        result.Rows.Single().Attributes.Count.ShouldBe(6);
        result.Rows.Single().Attributes[5].ShouldBe(new SheetAttribute("Attr 6", "Value 6"));
    }

    [Fact]
    public void A_value_that_is_not_a_number_is_a_problem_of_its_cell_and_the_row_is_still_read()
    {
        var result = Read(Book(sheet => Fill(
            sheet,
            2,
            (Name, "Case"),
            (ProductSheetColumns.Price, "abc"),
            (ProductSheetColumns.Quantity, "2.5"),
            (ProductSheetColumns.ReorderLevel, "1,000"),
            (ProductSheetColumns.WarrantyMonths, "-3"))));

        var row = result.Rows.Single();
        row.Name.ShouldBe("Case");
        row.Price.ShouldBeNull();
        row.Quantity.ShouldBeNull();
        row.ReorderLevel.ShouldBeNull();
        row.WarrantyMonths.ShouldBe(-3);
        result.Problems.Select(problem => problem.Column)
            .ShouldBe(new[] { ProductSheetColumns.Price, ProductSheetColumns.Quantity, ProductSheetColumns.ReorderLevel });
        result.Problems.ShouldAllBe(problem => problem.Row == 2 && problem.Message.Length > 0);
    }

    [Fact]
    public void The_condition_is_new_or_used_in_either_language()
    {
        var result = Read(Book(sheet =>
        {
            Fill(sheet, 2, (Name, "A"), (ProductSheetColumns.Condition, "جديد"));
            Fill(sheet, 3, (Name, "B"), (ProductSheetColumns.Condition, "new"));
            Fill(sheet, 4, (Name, "C"), (ProductSheetColumns.Condition, "USED"));
            Fill(sheet, 5, (Name, "D"), (ProductSheetColumns.Condition, "مستعمل"));
            Fill(sheet, 6, (Name, "E"), (ProductSheetColumns.Condition, "broken"));
            Fill(sheet, 7, (Name, "F"));
        }));

        result.Rows.Select(row => row.Condition)
            .ShouldBe(new SheetCondition?[] { SheetCondition.New, SheetCondition.New, SheetCondition.Used, SheetCondition.Used, null, null });
        result.Problems.Single().Row.ShouldBe(6);
        result.Problems.Single().Column.ShouldBe(ProductSheetColumns.Condition);
    }

    [Fact]
    public void The_products_sheet_is_read_wherever_it_is_and_otherwise_the_first_sheet()
    {
        var named = BookWithSheets(("Help", false), (ImportLimits.SheetName.ToLowerInvariant(), true));
        var only = BookWithSheets(("Sheet1", true));

        Read(named).Rows.Single().Name.ShouldBe("Found");
        Read(only).Rows.Single().Name.ShouldBe("Found");
    }

    [Fact]
    public async Task The_template_has_every_column_and_can_be_filled_and_read()
    {
        byte[] template;

        await using (var scope = CreateScope())
        {
            template = scope.ServiceProvider.GetRequiredService<IProductSheetTemplate>().Create();
        }

        using var workbook = new XLWorkbook(new MemoryStream(template));
        var sheet = workbook.Worksheet(ImportLimits.SheetName);
        sheet.Row(1).CellsUsed().Select(cell => cell.GetString()).ShouldBe(ProductSheetColumns.All);
        workbook.Worksheets.Any(item => item.Name == "Help").ShouldBeTrue();
        foreach (var column in new[] { ProductSheetColumns.Barcode, ProductSheetColumns.OtherCodes, ProductSheetColumns.Imei1, ProductSheetColumns.Imei2 })
        {
            sheet.Column(ColumnOf(sheet, column)).Style.NumberFormat.Format.ShouldBe("@");
        }

        Read(template).Rows.ShouldBeEmpty();
        Read(template).IsFailure.ShouldBeFalse();

        Fill(sheet, 2, (Name, "From the template"), (ProductSheetColumns.Quantity, 2));
        using var filled = new MemoryStream();
        workbook.SaveAs(filled);
        Read(filled.ToArray()).Rows.Single().Name.ShouldBe("From the template");
    }

    private static int ColumnOf(IXLWorksheet sheet, string column) =>
        sheet.Row(1).CellsUsed()
            .First(cell => string.Equals(cell.GetString().Trim(), column, StringComparison.OrdinalIgnoreCase))
            .Address.ColumnNumber;

    private static void Fill(IXLWorksheet sheet, int row, params (string Column, object Value)[] cells)
    {
        foreach (var (column, value) in cells)
        {
            var cell = sheet.Cell(row, ColumnOf(sheet, column));

            switch (value)
            {
                case string text:
                    cell.Value = text;
                    break;
                case double number:
                    cell.Value = number;
                    break;
                case int whole:
                    cell.Value = whole;
                    break;
                default:
                    throw new ArgumentException("Unsupported value.", nameof(cells));
            }
        }
    }

    private static void FillNames(IXLWorksheet sheet, int count)
    {
        var column = ColumnOf(sheet, Name);

        for (var row = 2; row < count + 2; row++)
        {
            sheet.Cell(row, column).Value = "P" + row;
        }
    }

    private static byte[] Book(Action<IXLWorksheet> fill, IReadOnlyList<string>? headers = null)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(ImportLimits.SheetName);
        var names = headers ?? ProductSheetColumns.All;

        for (var index = 0; index < names.Count; index++)
        {
            sheet.Cell(1, index + 1).Value = names[index];
        }

        fill(sheet);

        return Save(workbook);
    }

    private static byte[] BookWithSheets(params (string Name, bool WithProduct)[] sheets)
    {
        using var workbook = new XLWorkbook();

        foreach (var (name, withProduct) in sheets)
        {
            var sheet = workbook.Worksheets.Add(name);

            if (!withProduct)
            {
                sheet.Cell(1, 1).Value = "Not the products";
                continue;
            }

            for (var index = 0; index < ProductSheetColumns.All.Count; index++)
            {
                sheet.Cell(1, index + 1).Value = ProductSheetColumns.All[index];
            }

            Fill(sheet, 2, (Name, "Found"));
        }

        return Save(workbook);
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return stream.ToArray();
    }

    private SheetReadResult Read(byte[] bytes)
    {
        using var scope = CreateScope();
        using var stream = new MemoryStream(bytes);

        return scope.ServiceProvider.GetRequiredService<IProductSheetReader>().Read(stream);
    }
}
