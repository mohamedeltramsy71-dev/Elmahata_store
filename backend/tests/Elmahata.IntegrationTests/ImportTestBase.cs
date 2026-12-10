using System.Globalization;
using ClosedXML.Excel;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Imports;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Builds products files and previews them, for the tests of the import.</summary>
public abstract class ImportTestBase : StockCountTestBase
{
    protected const string Name = ProductSheetColumns.Name;
    protected const string Category = ProductSheetColumns.Category;
    protected const string Brand = ProductSheetColumns.Brand;
    protected const string Barcode = ProductSheetColumns.Barcode;
    protected const string Price = ProductSheetColumns.Price;
    protected const string MinPrice = ProductSheetColumns.MinPrice;
    protected const string Cost = ProductSheetColumns.Cost;
    protected const string Qty = ProductSheetColumns.Quantity;
    protected const string Imei1 = ProductSheetColumns.Imei1;
    protected const string Imei2 = ProductSheetColumns.Imei2;

    protected ImportTestBase(ApiFactory factory)
        : base(factory)
    {
    }

    protected static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One row of the file: the columns it fills and their values.</summary>
    protected static (string Column, object Value)[] Row(params (string Column, object Value)[] cells) => cells;

    protected static byte[] Book(params (string Column, object Value)[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(ImportLimits.SheetName);
        var headers = ProductSheetColumns.All;

        for (var index = 0; index < headers.Count; index++)
        {
            sheet.Cell(1, index + 1).Value = headers[index];
        }

        for (var line = 0; line < rows.Length; line++)
        {
            foreach (var (column, value) in rows[line])
            {
                var cell = sheet.Cell(line + 2, headers.ToList().IndexOf(column) + 1);

                switch (value)
                {
                    case string text:
                        cell.Value = text;
                        break;
                    case int whole:
                        cell.Value = whole;
                        break;
                    case double number:
                        cell.Value = number;
                        break;
                    default:
                        throw new ArgumentException("Unsupported value.", nameof(rows));
                }
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return stream.ToArray();
    }

    protected async Task<Result<ImportBatchDetails>> PreviewAsync(byte[] file, string name = "products.xlsx", int? branch = null)
    {
        await using var scope = CreateScope();
        using var stream = new MemoryStream(file);

        return await scope.ServiceProvider.GetRequiredService<ProductImportPreviewService>()
            .PreviewAsync(stream, name, branch, Token);
    }

    protected async Task<ImportBatchDetails> PreviewOkAsync(byte[] file)
    {
        var result = await PreviewAsync(file);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }

    protected async Task<int> AddBrandAsync(string name)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var brand = new Brand { Name = name };
        context.Brands.Add(brand);
        await context.SaveChangesAsync(Token);

        return brand.Id;
    }

    protected async Task AddCodeAsync(int variant, string code)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.ProductCodes.Add(new ProductCode
        {
            VariantId = variant,
            Code = code,
            CodeType = ProductCodeType.Barcode,
            IsPrimary = true,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedById = OwnerId,
        });
        await context.SaveChangesAsync(Token);
    }

    protected Task<List<ImportBatch>> BatchesAsync() =>
        ReadAsync(context => context.ImportBatches.IgnoreQueryFilters().OrderBy(batch => batch.Id).ToListAsync(Token));

    protected static bool Has(IEnumerable<ImportIssue> issues, int row, string column) =>
        issues.Any(issue => issue.Row == row && issue.Column == column);
}
