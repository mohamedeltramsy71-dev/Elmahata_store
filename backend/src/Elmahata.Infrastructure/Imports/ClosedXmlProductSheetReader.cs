using System.Globalization;
using ClosedXML.Excel;
using Elmahata.Application.Imports;

namespace Elmahata.Infrastructure.Imports;

internal sealed class ClosedXmlProductSheetReader : IProductSheetReader
{
    private static readonly char[] CodeSeparators = [';', ',', '؛', '،', '\n', '\r'];

    public SheetReadResult Read(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var bytes = ReadBounded(content);

        if (bytes is null)
        {
            return SheetReadResult.Failed(
                "file_too_large",
                $"حجم الملف أكبر من {ImportLimits.MaxFileBytes / (1024 * 1024)} ميجا.");
        }

        if (!WorkbookArchiveBoundary.Accept(bytes))
            return SheetReadResult.Failed("file_not_excel", "\u0645\u0644\u0641 Excel \u063a\u064a\u0631 \u0635\u0627\u0644\u062d \u0623\u0648 \u062a\u062c\u0627\u0648\u0632 \u062d\u062f\u0648\u062f \u0627\u0644\u062d\u062c\u0645 \u0627\u0644\u0645\u0633\u0645\u0648\u062d \u0628\u0647\u0627 \u0628\u0639\u062f \u0641\u0643 \u0627\u0644\u0636\u063a\u0637.");

        var workbook = TryOpen(bytes);

        if (workbook is null)
        {
            return SheetReadResult.Failed("file_not_excel", "الملف مش ملف Excel (xlsx) سليم.");
        }

        using (workbook)
        {
            return ReadWorkbook(workbook);
        }
    }

    // Stops reading as soon as the file is over the limit.
    private static byte[]? ReadBounded(Stream content)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;

        while ((read = content.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > ImportLimits.MaxFileBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    // Any file that is not a workbook fails in a different way, so every failure means the same.
    private static XLWorkbook? TryOpen(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);

            return new XLWorkbook(stream);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static SheetReadResult ReadWorkbook(XLWorkbook workbook)
    {
        var sheet = workbook.Worksheets.FirstOrDefault(item =>
                string.Equals(item.Name, ImportLimits.SheetName, StringComparison.OrdinalIgnoreCase))
            ?? workbook.Worksheets.FirstOrDefault();

        if (sheet is null)
        {
            return SheetReadResult.Failed("no_sheet", "الملف مفيهوش أي ورقة.");
        }

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var duplicated = new List<string>();

        foreach (var cell in sheet.Row(1).CellsUsed())
        {
            if (cell.HasFormula)
            {
                return FormulaNotAllowed();
            }

            var header = cell.GetString().Trim();

            if (header.Length > 0 && !columns.TryAdd(header, cell.Address.ColumnNumber))
            {
                duplicated.Add(header);
            }
        }

        var missing = ProductSheetColumns.All.Where(column => !columns.ContainsKey(column)).ToList();

        if (missing.Count > 0)
        {
            return SheetReadResult.Failed("missing_columns", "الأعمدة دي ناقصة في الملف: " + string.Join("، ", missing));
        }

        if (duplicated.Count > 0)
        {
            return SheetReadResult.Failed("duplicate_columns", "الأعمدة دي مكررة في الملف: " + string.Join("، ", duplicated));
        }

        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
        var rows = new List<SheetRow>();
        var problems = new List<SheetProblem>();

        for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
        {
            // Never read the Value of an uploaded formula. Unused columns remain ignored.
            if (ProductSheetColumns.All.Any(column => sheet.Cell(rowNumber, columns[column]).HasFormula))
            {
                return FormulaNotAllowed();
            }

            var row = ReadRow(sheet, columns, rowNumber, problems);

            if (row is null)
            {
                continue;
            }

            if (rows.Count == ImportLimits.MaxRows)
            {
                return SheetReadResult.Failed(
                    "too_many_rows",
                    $"عدد الصفوف أكبر من {ImportLimits.MaxRows}. قسّم الملف.");
            }

            rows.Add(row);
        }

        return new SheetReadResult(null, rows, problems);
    }

    private static SheetReadResult FormulaNotAllowed() =>
        SheetReadResult.Failed("formula_not_allowed", "\u0627\u0644\u0645\u0639\u0627\u062f\u0644\u0627\u062a \u063a\u064a\u0631 \u0645\u0633\u0645\u0648\u062d\u0629 \u0641\u064a \u0623\u0639\u0645\u062f\u0629 \u0627\u0644\u0627\u0633\u062a\u064a\u0631\u0627\u062f. \u062d\u0648\u0651\u0644\u0647\u0627 \u0625\u0644\u0649 \u0642\u064a\u0645 \u062b\u0627\u0628\u062a\u0629 \u0642\u0628\u0644 \u0631\u0641\u0639 \u0627\u0644\u0645\u0644\u0641.");

    // A row with nothing in it is skipped.
    private static SheetRow? ReadRow(
        IXLWorksheet sheet,
        Dictionary<string, int> columns,
        int rowNumber,
        List<SheetProblem> problems)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var column in ProductSheetColumns.All)
        {
            values[column] = ReadText(sheet.Cell(rowNumber, columns[column]), rowNumber, column, problems);
        }

        if (values.Values.All(value => value is null))
        {
            return null;
        }

        var attributes = new List<SheetAttribute>();

        for (var pair = 1; pair <= ProductSheetColumns.AttributePairs; pair++)
        {
            var nameColumn = ProductSheetColumns.AttributeName(pair);
            var valueColumn = ProductSheetColumns.AttributeValue(pair);
            var name = values[nameColumn];
            var value = values[valueColumn];

            if (name is null && value is null)
            {
                continue;
            }

            if (name is null || value is null)
            {
                problems.Add(new SheetProblem(
                    rowNumber,
                    name is null ? nameColumn : valueColumn,
                    "الخاصية وقيمتها لازم يتكتبوا مع بعض."));

                continue;
            }

            attributes.Add(new SheetAttribute(name, value));
        }

        return new SheetRow(
            rowNumber,
            values[ProductSheetColumns.Name],
            values[ProductSheetColumns.Category],
            values[ProductSheetColumns.Brand],
            attributes,
            values[ProductSheetColumns.Barcode],
            SplitCodes(values[ProductSheetColumns.OtherCodes]),
            ParseDecimal(values[ProductSheetColumns.Price], rowNumber, ProductSheetColumns.Price, problems),
            ParseDecimal(values[ProductSheetColumns.MinPrice], rowNumber, ProductSheetColumns.MinPrice, problems),
            ParseDecimal(values[ProductSheetColumns.Cost], rowNumber, ProductSheetColumns.Cost, problems),
            ParseInt(values[ProductSheetColumns.Quantity], rowNumber, ProductSheetColumns.Quantity, problems),
            ParseInt(values[ProductSheetColumns.ReorderLevel], rowNumber, ProductSheetColumns.ReorderLevel, problems),
            ParseInt(values[ProductSheetColumns.WarrantyMonths], rowNumber, ProductSheetColumns.WarrantyMonths, problems),
            values[ProductSheetColumns.Imei1],
            values[ProductSheetColumns.Imei2],
            ParseCondition(values[ProductSheetColumns.Condition], rowNumber, problems));
    }

    // A number cell is turned into its digits, so a barcode or an IMEI never shows as 3.5E+14 or 123.0.
    private static string? ReadText(IXLCell cell, int row, string column, List<SheetProblem> problems)
    {
        var value = cell.Value;

        if (value.IsBlank)
        {
            return null;
        }

        string text;

        if (value.IsText)
        {
            text = value.GetText();
        }
        else if (value.IsNumber && double.IsFinite(value.GetNumber()) && Math.Abs(value.GetNumber()) < 1e27)
        {
            text = ((decimal)value.GetNumber()).ToString("0.############", CultureInfo.InvariantCulture);
        }
        else
        {
            problems.Add(new SheetProblem(row, column, "القيمة في الخلية مش مفهومة (لازم نص أو رقم)."));

            return null;
        }

        text = text.Trim();

        return text.Length == 0 ? null : text;
    }

    private static List<string> SplitCodes(string? text)
    {
        if (text is null)
        {
            return [];
        }

        return text
            .Split(CodeSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static decimal? ParseDecimal(string? text, int row, string column, List<SheetProblem> problems)
    {
        if (text is null)
        {
            return null;
        }

        // Thousands separators are refused on purpose, because 1,200 and 1,5 mean different things to different people.
        if (decimal.TryParse(
                ToAsciiNumber(text),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var number))
        {
            return number;
        }

        problems.Add(new SheetProblem(row, column, "القيمة مش رقم صحيح."));

        return null;
    }

    private static int? ParseInt(string? text, int row, string column, List<SheetProblem> problems)
    {
        if (text is null)
        {
            return null;
        }

        if (int.TryParse(ToAsciiNumber(text), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        problems.Add(new SheetProblem(row, column, "القيمة لازم تكون رقم صحيح من غير كسور."));

        return null;
    }

    private static SheetCondition? ParseCondition(string? text, int row, List<SheetProblem> problems)
    {
        if (text is null)
        {
            return null;
        }

        if (text.Equals("New", StringComparison.OrdinalIgnoreCase) || text == "جديد")
        {
            return SheetCondition.New;
        }

        if (text.Equals("Used", StringComparison.OrdinalIgnoreCase) || text == "مستعمل")
        {
            return SheetCondition.Used;
        }

        problems.Add(new SheetProblem(row, ProductSheetColumns.Condition, "الحالة لازم تكون New أو Used (جديد أو مستعمل)."));

        return null;
    }

    // Arabic-Indic and Persian digits become ASCII, and the Arabic decimal point a dot.
    private static string ToAsciiNumber(string text)
    {
        var characters = new List<char>(text.Length);

        foreach (var character in text)
        {
            switch (character)
            {
                case >= '٠' and <= '٩':
                    characters.Add((char)('0' + (character - '٠')));
                    break;
                case >= '۰' and <= '۹':
                    characters.Add((char)('0' + (character - '۰')));
                    break;
                case '٫':
                    characters.Add('.');
                    break;
                case '٬':
                    break;
                default:
                    characters.Add(character);
                    break;
            }
        }

        return new string(characters.ToArray());
    }
}
