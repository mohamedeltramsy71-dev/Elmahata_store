using Elmahata.Application.Settings;
using Elmahata.Domain.Printing;

namespace Elmahata.Application.Printing;

/// <summary>The initial templates of a branch. They are adjusted later to match the printers.</summary>
public static class DefaultPrintProfiles
{
    public static IReadOnlyList<PrintProfile> Create(int branchId) =>
        [Receipt(branchId), BarcodeLabel(branchId)];

    private static PrintProfile Receipt(int branchId) => new()
    {
        BranchId = branchId,
        Kind = PrintKind.Receipt,
        Name = "إيصال 80 مم",
        WidthMm = 80,
        IsDefault = true,
        ReceiptSettings = new ReceiptSettings
        {
            ShowStoreName = true,
            ShowBranchAddress = true,
            ShowPhone = true,
            ShowCashierName = true,
            ShowCustomerName = true,
            FooterNote = "شكراً لتعاملكم معنا",
            FontSize = 9,
            Copies = 1,
        },
    };

    private static PrintProfile BarcodeLabel(int branchId) => new()
    {
        BranchId = branchId,
        Kind = PrintKind.BarcodeLabel,
        Name = "ملصق 32×25 مم",
        WidthMm = 32,
        HeightMm = 25,
        IsDefault = true,
        BarcodeLabelSettings = new BarcodeLabelSettings
        {
            MarginTopMm = 1,
            MarginLeftMm = 1,
            BarcodeHeightMm = 12,
            Symbology = BarcodeSymbology.Qr,
            CodeSource = BarcodeCodeSource.Barcode,
            ShowStoreName = true,
            StoreNameText = DefaultSettings.StoreName,
            ShowItemName = true,
            ShowPrice = true,
            FontName = "Arial",
            TitleFontSize = 7,
            ItemNameFontSize = 6,
            CodeFontSize = 6,
            PriceFontSize = 8,
            LabelsPerRow = 1,
            GapBetweenLabelsMm = 2,
        },
    };
}
