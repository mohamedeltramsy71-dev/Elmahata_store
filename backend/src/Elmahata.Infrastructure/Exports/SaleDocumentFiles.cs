using System.Globalization;
using ClosedXML.Excel;
using Elmahata.Application.Sales;
using Elmahata.Domain.Sales;
using Microsoft.Extensions.Configuration;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Elmahata.Infrastructure.Exports;

internal sealed class SaleDocumentFiles : ISaleDocumentFiles
{
    private static readonly string[] InvoiceHeaders =
    [
        "رقم الفاتورة", "الفرع", "الكاشير", "العميل", "الهاتف", "التاريخ UTC", "الحالة",
        "الإجمالي", "المدفوع", "المتبقي", "رصيد مستخدم", "تسوية الاستبدال",
    ];

    public SaleDocumentFiles(IConfiguration configuration)
    {
        QuestPDF.Settings.License = configuration.GetValue("SalesPdf:License", LicenseType.Community);
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
        FontManager.RegisterFontFromEmbeddedResource(
            typeof(SaleDocumentFiles).Assembly, "Elmahata.Infrastructure.Exports.Fonts.DejaVuSans.ttf");
        FontManager.RegisterFontFromEmbeddedResource(
            typeof(SaleDocumentFiles).Assembly, "Elmahata.Infrastructure.Exports.Fonts.DejaVuSans-Bold.ttf");
    }

    public byte[] InvoiceListExcel(IReadOnlyList<SaleInvoiceRow> invoices)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("الفواتير");
        sheet.RightToLeft = true;
        for (int index = 0; index < InvoiceHeaders.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = InvoiceHeaders[index];
        }

        sheet.Range(1, 1, 1, InvoiceHeaders.Length).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        for (int index = 0; index < invoices.Count; index++)
        {
            var invoice = invoices[index];
            int row = index + 2;
            sheet.Cell(row, 1).Value = invoice.Number;
            sheet.Cell(row, 2).Value = invoice.BranchName;
            sheet.Cell(row, 3).Value = invoice.CashierName;
            sheet.Cell(row, 4).Value = invoice.CustomerName ?? string.Empty;
            sheet.Cell(row, 5).Value = invoice.CustomerPhone ?? string.Empty;
            sheet.Cell(row, 6).Value = invoice.PostedAtUtc;
            sheet.Cell(row, 7).Value = Status(invoice.Status);
            sheet.Cell(row, 8).Value = invoice.Total;
            sheet.Cell(row, 9).Value = invoice.Paid;
            sheet.Cell(row, 10).Value = invoice.Due;
            sheet.Cell(row, 11).Value = invoice.UsedAccountCredit;
            sheet.Cell(row, 12).Value = invoice.ExchangeOffset;
        }

        sheet.Column(6).Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
        sheet.Columns(8, 12).Style.NumberFormat.Format = "#,##0.00";
        sheet.Columns(1, 12).Width = 22;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public byte[] InvoiceListPdf(IReadOnlyList<SaleInvoiceRow> invoices) =>
        Render("الفواتير", landscape: true, content => content.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                foreach (var _ in InvoiceHeaders)
                {
                    columns.RelativeColumn();
                }
            });
            table.Header(header =>
            {
                foreach (var title in InvoiceHeaders)
                {
                    header.Cell().Element(Header).Text(title);
                }
            });
            foreach (var invoice in invoices)
            {
                string[] values =
                [
                    invoice.Number, invoice.BranchName, invoice.CashierName, invoice.CustomerName ?? "—",
                    invoice.CustomerPhone ?? "—", Date(invoice.PostedAtUtc), Status(invoice.Status),
                    Money(invoice.Total), Money(invoice.Paid), Money(invoice.Due),
                    Money(invoice.UsedAccountCredit), Money(invoice.ExchangeOffset),
                ];
                foreach (var value in values)
                {
                    table.Cell().Element(Cell).Text(value);
                }
            }

            if (invoices.Count == 0)
            {
                table.Cell().ColumnSpan((uint)InvoiceHeaders.Length).Padding(8).Text("لا توجد فواتير في النطاق المحدد.");
            }
        }));

    public byte[] ReceiptPdf(SaleReceipt receipt) =>
        Render($"فاتورة {receipt.Invoice.Number}", landscape: false, content => content.Column(column =>
        {
            column.Spacing(6);
            column.Item().Text(receipt.StoreName).Bold();
            column.Item().Text($"{receipt.Invoice.BranchName} · {Date(receipt.Invoice.PostedAtUtc)} UTC");
            column.Item().Text(Status(receipt.Invoice.Status));
            if (!string.IsNullOrWhiteSpace(receipt.Invoice.CustomerName))
            {
                column.Item().Text(receipt.Invoice.CustomerName);
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3);
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                });
                table.Header(header =>
                {
                    foreach (string title in new[] { "الصنف", "الكمية", "سعر الوحدة", "الصافي" })
                    {
                        header.Cell().Element(Header).Text(title);
                    }
                });
                foreach (var line in receipt.Lines)
                {
                    table.Cell().Element(Cell).Text($"{line.ProductName} {line.Variant}".Trim());
                    table.Cell().Element(Cell).Text(line.Quantity.ToString(CultureInfo.InvariantCulture));
                    table.Cell().Element(Cell).Text(Money(line.UnitPrice));
                    table.Cell().Element(Cell).Text(Money(line.NetAmount));
                    foreach (var unit in line.Units)
                    {
                        table.Cell().ColumnSpan(4).Element(Cell)
                            .Text(unit.Serial2 is null ? unit.Serial1 : $"{unit.Serial1} / {unit.Serial2}");
                    }
                }
            });

            column.Item().Text($"صافي الأصناف {Money(receipt.GoodsNet)}");
            column.Item().Text($"التوصيل {Money(receipt.DeliveryFee)}");
            column.Item().Text($"الإجمالي {Money(receipt.Total)} {receipt.Currency}").Bold();
            column.Item().Text($"المدفوع {Money(receipt.Paid)}");
            foreach (var payment in receipt.Payments)
            {
                column.Item().Text($"{payment.PaymentMethodName} {Money(payment.Amount)}");
            }

            if (receipt.UsedAccountCredit != 0)
            {
                column.Item().Text($"رصيد مستخدم {Money(receipt.UsedAccountCredit)}");
            }

            if (receipt.ExchangeOffset != 0)
            {
                column.Item().Text($"تسوية الاستبدال {Money(receipt.ExchangeOffset)}");
            }

            column.Item().Text($"المتبقي {Money(receipt.Due)}");
        }));

    private static byte[] Render(string title, bool landscape, Action<IContainer> content) =>
        Document.Create(document => document.Page(page =>
        {
            page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(24);
            page.DefaultTextStyle(style => style.FontSize(10).FontFamily("DejaVu Sans", "Lato"));
            page.Header().ContentFromRightToLeft().PaddingBottom(10).Text(title).FontSize(15).Bold();
            content(page.Content().ContentFromRightToLeft());
            page.Footer().AlignCenter().Text(text => text.CurrentPageNumber());
        })).GeneratePdf();

    private static IContainer Header(IContainer container) => Cell(container.Background(Colors.Grey.Lighten3));

    private static IContainer Cell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Date(DateTime date) => date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Status(SaleInvoiceStatus status) => status switch
    {
        SaleInvoiceStatus.Posted => "مرحّلة",
        SaleInvoiceStatus.Cancelled => "ملغاة",
        _ => status.ToString(),
    };
}
