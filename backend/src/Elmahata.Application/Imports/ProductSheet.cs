namespace Elmahata.Application.Imports;

/// <summary>The size limits of an import file.</summary>
public static class ImportLimits
{
    public const int MaxFileBytes = 5 * 1024 * 1024;

    public const int MaxRows = 20_000;

    /// <summary>The sheet that holds the products. When it is missing the first sheet is read.</summary>
    public const string SheetName = "Products";
}

/// <summary>The columns of the template. A file must have all of them, in any order.</summary>
public static class ProductSheetColumns
{
    public const string Name = "Name";
    public const string Category = "Category";
    public const string Brand = "Brand";
    public const string Barcode = "Barcode";
    public const string OtherCodes = "OtherCodes";
    public const string Price = "Price";
    public const string MinPrice = "MinPrice";
    public const string Cost = "Cost";
    public const string Quantity = "Qty";
    public const string ReorderLevel = "ReorderLevel";
    public const string WarrantyMonths = "WarrantyMonths";
    public const string Imei1 = "IMEI1";
    public const string Imei2 = "IMEI2";
    public const string Condition = "Condition";

    /// <summary>Each row can name up to this many pairs of an attribute and its value.</summary>
    public const int AttributePairs = 6;

    public static IReadOnlyList<string> All { get; } = Build();

    public static string AttributeName(int pair) => "Attr" + pair.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string AttributeValue(int pair) => "Value" + pair.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static List<string> Build()
    {
        var columns = new List<string> { Name, Category, Brand };

        for (var pair = 1; pair <= AttributePairs; pair++)
        {
            columns.Add(AttributeName(pair));
            columns.Add(AttributeValue(pair));
        }

        columns.AddRange([Barcode, OtherCodes, Price, MinPrice, Cost, Quantity, ReorderLevel, WarrantyMonths, Imei1, Imei2, Condition]);

        return columns;
    }
}

public enum SheetCondition
{
    New = 1,
    Used = 2,
}

public sealed record SheetAttribute(string Name, string Value);

/// <summary>One row of the file as it was read. A value that could not be read is null and has a problem.</summary>
public sealed record SheetRow(
    int RowNumber,
    string? Name,
    string? Category,
    string? Brand,
    IReadOnlyList<SheetAttribute> Attributes,
    string? Barcode,
    IReadOnlyList<string> OtherCodes,
    decimal? Price,
    decimal? MinPrice,
    decimal? Cost,
    int? Quantity,
    int? ReorderLevel,
    int? WarrantyMonths,
    string? Imei1,
    string? Imei2,
    SheetCondition? Condition);

/// <summary>A problem in one cell.</summary>
public sealed record SheetProblem(int Row, string Column, string Message);

/// <summary>A problem that stops the whole file from being read.</summary>
public sealed record FileProblem(string Code, string Message);

public sealed record SheetReadResult(
    FileProblem? Failure,
    IReadOnlyList<SheetRow> Rows,
    IReadOnlyList<SheetProblem> Problems)
{
    public bool IsFailure => Failure is not null;

    public static SheetReadResult Failed(string code, string message) =>
        new(new FileProblem(code, message), [], []);
}

/// <summary>Reads the products file. It checks the shape of the file, not the business rules.</summary>
public interface IProductSheetReader
{
    SheetReadResult Read(Stream content);
}

/// <summary>Builds the empty Excel template that the import accepts.</summary>
public interface IProductSheetTemplate
{
    byte[] Create();
}
