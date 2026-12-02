using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Printing;

namespace Elmahata.Application.Printing;

/// <summary>The details written for a template, new or existing.</summary>
public abstract class PrintProfileRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [Millimeters(ErrorMessage = ValidationMessages.Millimeters)]
    public decimal? WidthMm { get; init; }

    /// <summary>Needed for a label. A receipt is as long as its content.</summary>
    [Millimeters(ErrorMessage = ValidationMessages.Millimeters)]
    public decimal? HeightMm { get; init; }

    /// <summary>Only for a label template.</summary>
    public BarcodeLabelSettingsRequest? BarcodeLabel { get; init; }

    /// <summary>Only for a receipt template.</summary>
    public ReceiptSettingsRequest? Receipt { get; init; }
}

public sealed class CreatePrintProfileRequest : PrintProfileRequest
{
    /// <summary>A label or a receipt. It cannot be changed later.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [EnumDataType(typeof(PrintKind), ErrorMessage = ValidationMessages.EnumValue)]
    public PrintKind? Kind { get; init; }

    /// <summary>The main branch when left out. It cannot be changed later.</summary>
    public int? BranchId { get; init; }
}

public sealed class UpdatePrintProfileRequest : PrintProfileRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}

public sealed class BarcodeLabelSettingsRequest
{
    private readonly string? _storeNameText;

    [Millimeters(AllowZero = true, ErrorMessage = ValidationMessages.MillimetersOrZero)]
    public decimal MarginTopMm { get; init; }

    [Millimeters(AllowZero = true, ErrorMessage = ValidationMessages.MillimetersOrZero)]
    public decimal MarginLeftMm { get; init; }

    [Millimeters(ErrorMessage = ValidationMessages.Millimeters)]
    public decimal BarcodeHeightMm { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [EnumDataType(typeof(BarcodeSymbology), ErrorMessage = ValidationMessages.EnumValue)]
    public BarcodeSymbology? Symbology { get; init; }

    /// <summary>Which of the codes of the product is printed.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [EnumDataType(typeof(BarcodeCodeSource), ErrorMessage = ValidationMessages.EnumValue)]
    public BarcodeCodeSource? CodeSource { get; init; }

    public bool ShowItemName { get; init; }

    public bool ShowItemCode { get; init; }

    public bool ShowPrice { get; init; }

    public bool ShowStoreName { get; init; }

    /// <summary>Blank means no text.</summary>
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? StoreNameText
    {
        get => _storeNameText;
        init => _storeNameText = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(50, ErrorMessage = ValidationMessages.MaxLength)]
    public string FontName { get; init; } = string.Empty;

    [Range(1, 72, ErrorMessage = ValidationMessages.Range)]
    public byte TitleFontSize { get; init; }

    [Range(1, 72, ErrorMessage = ValidationMessages.Range)]
    public byte ItemNameFontSize { get; init; }

    [Range(1, 72, ErrorMessage = ValidationMessages.Range)]
    public byte CodeFontSize { get; init; }

    [Range(1, 72, ErrorMessage = ValidationMessages.Range)]
    public byte PriceFontSize { get; init; }

    /// <summary>One label, or two side by side.</summary>
    [Range(1, 2, ErrorMessage = ValidationMessages.Range)]
    public byte LabelsPerRow { get; init; }

    public bool DoubleVertical { get; init; }

    [Millimeters(AllowZero = true, ErrorMessage = ValidationMessages.MillimetersOrZero)]
    public decimal GapBetweenLabelsMm { get; init; }

    public bool PriceIncludesTax { get; init; }

    public bool ItemNameTwoLines { get; init; }
}

/// <summary>The logo is sent on its own, so it is not part of this request.</summary>
public sealed class ReceiptSettingsRequest
{
    private readonly string? _footerNote;

    /// <summary>Only a template that has a logo can show it.</summary>
    public bool ShowLogo { get; init; }

    public bool ShowStoreName { get; init; }

    public bool ShowBranchAddress { get; init; }

    public bool ShowPhone { get; init; }

    public bool ShowCashierName { get; init; }

    public bool ShowCustomerName { get; init; }

    public bool ShowWarrantyTerms { get; init; }

    /// <summary>Blank means no note.</summary>
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? FooterNote
    {
        get => _footerNote;
        init => _footerNote = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    [Range(1, 72, ErrorMessage = ValidationMessages.Range)]
    public byte FontSize { get; init; }

    [Range(1, 10, ErrorMessage = ValidationMessages.Range)]
    public byte Copies { get; init; }
}
