using System.Linq.Expressions;
using Elmahata.Domain.Printing;

namespace Elmahata.Application.Printing;

/// <summary>
/// One description of how a template is shown, used both for the database query and for
/// a template already in memory, so the two can never differ.
/// </summary>
internal static class PrintProfileMapping
{
    public static readonly Expression<Func<PrintProfile, PrintProfileDetails>> Projection =
        profile => new PrintProfileDetails(
            profile.Id,
            profile.BranchId,
            profile.Kind,
            profile.Name,
            profile.WidthMm,
            profile.HeightMm,
            profile.IsDefault,
            profile.IsActive,
            profile.BarcodeLabelSettings == null
                ? null
                : new BarcodeLabelDetails(
                    profile.BarcodeLabelSettings.MarginTopMm,
                    profile.BarcodeLabelSettings.MarginLeftMm,
                    profile.BarcodeLabelSettings.BarcodeHeightMm,
                    profile.BarcodeLabelSettings.Symbology,
                    profile.BarcodeLabelSettings.CodeSource,
                    profile.BarcodeLabelSettings.ShowItemName,
                    profile.BarcodeLabelSettings.ShowItemCode,
                    profile.BarcodeLabelSettings.ShowPrice,
                    profile.BarcodeLabelSettings.ShowStoreName,
                    profile.BarcodeLabelSettings.StoreNameText,
                    profile.BarcodeLabelSettings.FontName,
                    profile.BarcodeLabelSettings.TitleFontSize,
                    profile.BarcodeLabelSettings.ItemNameFontSize,
                    profile.BarcodeLabelSettings.CodeFontSize,
                    profile.BarcodeLabelSettings.PriceFontSize,
                    profile.BarcodeLabelSettings.LabelsPerRow,
                    profile.BarcodeLabelSettings.DoubleVertical,
                    profile.BarcodeLabelSettings.GapBetweenLabelsMm,
                    profile.BarcodeLabelSettings.PriceIncludesTax,
                    profile.BarcodeLabelSettings.ItemNameTwoLines),
            profile.ReceiptSettings == null
                ? null
                : new ReceiptDetails(
                    profile.ReceiptSettings.ShowLogo,
                    profile.ReceiptSettings.LogoImage != null,
                    profile.ReceiptSettings.ShowStoreName,
                    profile.ReceiptSettings.ShowBranchAddress,
                    profile.ReceiptSettings.ShowPhone,
                    profile.ReceiptSettings.ShowCashierName,
                    profile.ReceiptSettings.ShowCustomerName,
                    profile.ReceiptSettings.ShowWarrantyTerms,
                    profile.ReceiptSettings.FooterNote,
                    profile.ReceiptSettings.FontSize,
                    profile.ReceiptSettings.Copies));

    private static readonly Func<PrintProfile, PrintProfileDetails> Compiled = Projection.Compile();

    public static PrintProfileDetails ToDetails(PrintProfile profile) => Compiled(profile);
}
