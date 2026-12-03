using Elmahata.Domain.Printing;

namespace Elmahata.Application.Printing;

/// <summary>
/// A template with its settings. The logo is never part of it: only whether there is one,
/// and it is read on its own.
/// </summary>
public sealed record PrintProfileDetails(
    int Id,
    int BranchId,
    PrintKind Kind,
    string Name,
    decimal WidthMm,
    decimal? HeightMm,
    bool IsDefault,
    bool IsActive,
    BarcodeLabelDetails? BarcodeLabel,
    ReceiptDetails? Receipt);

public sealed record BarcodeLabelDetails(
    decimal MarginTopMm,
    decimal MarginLeftMm,
    decimal BarcodeHeightMm,
    BarcodeSymbology Symbology,
    BarcodeCodeSource CodeSource,
    bool ShowItemName,
    bool ShowItemCode,
    bool ShowPrice,
    bool ShowStoreName,
    string? StoreNameText,
    string FontName,
    byte TitleFontSize,
    byte ItemNameFontSize,
    byte CodeFontSize,
    byte PriceFontSize,
    byte LabelsPerRow,
    bool DoubleVertical,
    decimal GapBetweenLabelsMm,
    bool PriceIncludesTax,
    bool ItemNameTwoLines);

public sealed record ReceiptDetails(
    bool ShowLogo,
    bool HasLogo,
    bool ShowStoreName,
    bool ShowBranchAddress,
    bool ShowPhone,
    bool ShowCashierName,
    bool ShowCustomerName,
    bool ShowWarrantyTerms,
    string? FooterNote,
    byte FontSize,
    byte Copies);
