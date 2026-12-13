using System.Globalization;
using ClosedXML.Excel;
using Elmahata.Application.Finance;
using Microsoft.Extensions.Configuration;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Elmahata.Infrastructure.Exports;

internal sealed class FinanceReportFiles(IConfiguration configuration) : IFinanceReportFiles
{
    public byte[] Excel(FinanceReportDocument document)
    {
        using var workbook = new XLWorkbook();
        foreach (var section in document.Sections)
        {
            var sheet = workbook.Worksheets.Add(section.Title);
            sheet.RightToLeft = true;
            for (int column = 0; column < section.Headers.Length; column++)
            {
                sheet.Cell(1, column + 1).Value = section.Headers[column];
            }

            sheet.Range(1, 1, 1, section.Headers.Length).Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);
            sheet.Columns(1, section.Headers.Length).Width = section.Headers.Length == 2 ? 33 : 23;
            for (int row = 0; row < section.Rows.Length; row++)
            {
                for (int column = 0; column < section.Headers.Length; column++)
                {
                    WriteExcelCell(sheet.Cell(row + 2, column + 1), section.Rows[row][column]);
                }
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public byte[] Pdf(FinanceReportDocument document)
    {
        ReportPdf.Configure(configuration);
        return ReportPdf.Render(document.Title, landscape: true, content => content.Column(column =>
        {
            column.Spacing(8);
            foreach (var section in document.Sections)
            {
                column.Item().ShowEntire().Text(section.Title).Bold();
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        foreach (var _ in section.Headers)
                        {
                            columns.RelativeColumn();
                        }
                    });
                    table.Header(header =>
                    {
                        foreach (string title in section.Headers)
                        {
                            header.Cell().Background(Colors.Grey.Lighten3).Element(Cell).Text(title).SemiBold();
                        }
                    });
                    foreach (var row in section.Rows)
                    {
                        foreach (var value in row)
                        {
                            table.Cell().Element(Cell).Text(PdfText(value));
                        }
                    }

                    if (section.Rows.Length == 0)
                    {
                        table.Cell().ColumnSpan((uint)section.Headers.Length).Element(Cell).Text("لا توجد نتائج مطابقة.");
                    }
                });
            }
        }));
    }

    private static void WriteExcelCell(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                break;
            case DateTime date:
                cell.Value = date;
                cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
                break;
            case decimal amount:
                cell.Value = amount;
                cell.Style.NumberFormat.Format = "#,##0.00##";
                break;
            case int count:
                cell.Value = count;
                break;
            case long quantity:
                cell.Value = quantity;
                break;
            case string text:
                cell.Value = text;
                break;
            default:
                throw new InvalidOperationException("Unsupported finance report value.");
        }
    }

    private static IContainer Cell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).DefaultTextStyle(s => s.FontSize(8));

    private static string PdfText(object? value) => value switch
    {
        null => "—",
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        decimal amount => amount.ToString("#,##0.00##", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };
}
