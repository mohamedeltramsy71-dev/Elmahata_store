using Microsoft.Extensions.Configuration;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Elmahata.Infrastructure.Exports;

internal static class ReportPdf
{
    private static readonly object FontLock = new();
    private static bool _fontsRegistered;

    internal static void Configure(IConfiguration configuration)
    {
        lock (FontLock)
        {
            QuestPDF.Settings.License = configuration.GetValue("SalesPdf:License", LicenseType.Community);
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
            if (!_fontsRegistered)
            {
                FontManager.RegisterFontFromEmbeddedResource(typeof(ReportPdf).Assembly, "Elmahata.Infrastructure.Exports.Fonts.DejaVuSans.ttf");
                FontManager.RegisterFontFromEmbeddedResource(typeof(ReportPdf).Assembly, "Elmahata.Infrastructure.Exports.Fonts.DejaVuSans-Bold.ttf");
                _fontsRegistered = true;
            }
        }
    }

    internal static byte[] Render(string title, bool landscape, Action<IContainer> content) =>
        Document.Create(document => document.Page(page =>
        {
            page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(24);
            page.DefaultTextStyle(style => style.FontSize(10).FontFamily("DejaVu Sans", "Lato"));
            page.Header().ContentFromRightToLeft().PaddingBottom(10).Text(title).FontSize(15).Bold();
            content(page.Content().ContentFromRightToLeft());
            page.Footer().AlignCenter().Text(text => text.CurrentPageNumber());
        })).GeneratePdf();
}
