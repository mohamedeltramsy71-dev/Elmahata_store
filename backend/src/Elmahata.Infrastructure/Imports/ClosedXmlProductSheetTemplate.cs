using ClosedXML.Excel;
using Elmahata.Application.Imports;

namespace Elmahata.Infrastructure.Imports;

internal sealed class ClosedXmlProductSheetTemplate : IProductSheetTemplate
{
    // Codes and IMEIs are text, so Excel keeps their leading zeros and all their digits.
    private static readonly string[] TextColumns =
    [
        ProductSheetColumns.Barcode,
        ProductSheetColumns.OtherCodes,
        ProductSheetColumns.Imei1,
        ProductSheetColumns.Imei2,
    ];

    private static readonly (string Column, string Note)[] Help =
    [
        (ProductSheetColumns.Name, "اسم المنتج. مطلوب."),
        (ProductSheetColumns.Category, "اسم الفئة. مطلوب."),
        (ProductSheetColumns.Brand, "اسم الماركة. اختياري."),
        ("Attr1 / Value1 … Attr6 / Value6", "حتى 6 أزواج (الخاصية، القيمة) مثل اللون / أحمر. الخاصية وقيمتها يتكتبوا مع بعض."),
        (ProductSheetColumns.Barcode, "الباركود. لو الكود موجود قبل كده يتحدّث المنتج بدل ما يتكرر."),
        (ProductSheetColumns.OtherCodes, "أكواد تانية للمنتج، يفصل بينها ; أو ,"),
        (ProductSheetColumns.Price, "سعر البيع."),
        (ProductSheetColumns.MinPrice, "الحد الأدنى للبيع."),
        (ProductSheetColumns.Cost, "تكلفة الوحدة. بتتحول لمتوسط تكلفة الفرع."),
        (ProductSheetColumns.Quantity, "الكمية الافتتاحية في البضاعة. للأجهزة اللي بسيريال سيبها فاضية واكتب صف لكل قطعة."),
        (ProductSheetColumns.ReorderLevel, "حد التنبيه عند نقص الكمية."),
        (ProductSheetColumns.WarrantyMonths, "مدة الضمان بالشهور."),
        ("IMEI1 / IMEI2", "للأجهزة: صف لكل قطعة، فيه IMEI 1 وIMEI 2 لو موجود."),
        (ProductSheetColumns.Condition, "حالة القطعة: New أو Used (جديد أو مستعمل)."),
    ];

    public byte[] Create()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(ImportLimits.SheetName);
        var columns = ProductSheetColumns.All;

        for (var index = 0; index < columns.Count; index++)
        {
            var number = index + 1;
            var column = sheet.Column(number);
            column.Width = 18;

            if (TextColumns.Contains(columns[index], StringComparer.Ordinal))
            {
                column.Style.NumberFormat.Format = "@";
            }

            var header = sheet.Cell(1, number);
            header.Value = columns[index];
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        sheet.SheetView.FreezeRows(1);
        AddHelp(workbook);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return stream.ToArray();
    }

    private static void AddHelp(XLWorkbook workbook)
    {
        var help = workbook.Worksheets.Add("Help");
        help.Column(1).Width = 32;
        help.Column(2).Width = 90;
        help.Cell(1, 1).Value = "Column";
        help.Cell(1, 2).Value = "Notes";
        help.Row(1).Style.Font.Bold = true;

        for (var index = 0; index < Help.Length; index++)
        {
            help.Cell(index + 2, 1).Value = Help[index].Column;
            help.Cell(index + 2, 2).Value = Help[index].Note;
        }
    }
}
