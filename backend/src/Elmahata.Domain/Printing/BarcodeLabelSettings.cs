namespace Elmahata.Domain.Printing;

public class BarcodeLabelSettings
{
    public int PrintProfileId { get; set; }

    public PrintProfile PrintProfile { get; set; } = null!;

    public decimal MarginTopMm { get; set; }

    public decimal MarginLeftMm { get; set; }

    public decimal BarcodeHeightMm { get; set; }

    public BarcodeSymbology Symbology { get; set; }

    public BarcodeCodeSource CodeSource { get; set; }

    public bool ShowItemName { get; set; }

    public bool ShowItemCode { get; set; }

    public bool ShowPrice { get; set; }

    public bool ShowStoreName { get; set; }

    public string? StoreNameText { get; set; }

    public string FontName { get; set; } = string.Empty;

    public byte TitleFontSize { get; set; }

    public byte ItemNameFontSize { get; set; }

    public byte CodeFontSize { get; set; }

    public byte PriceFontSize { get; set; }

    /// <summary>One label, or two side by side.</summary>
    public byte LabelsPerRow { get; set; } = 1;

    public bool DoubleVertical { get; set; }

    public decimal GapBetweenLabelsMm { get; set; }

    public bool PriceIncludesTax { get; set; }

    public bool ItemNameTwoLines { get; set; }
}
