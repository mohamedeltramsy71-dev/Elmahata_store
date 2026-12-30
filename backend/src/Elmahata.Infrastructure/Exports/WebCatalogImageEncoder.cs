using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Elmahata.Infrastructure.Exports;

public sealed class WebCatalogImageEncoder(IConfiguration configuration, ILogger<WebCatalogImageEncoder> logger)
    : IWebCatalogImageEncoder
{
    private static readonly int[] Widths = [320, 640, 1280];

    public IReadOnlyList<WebEncodedCatalogImage> Encode(byte[] source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var variants = new List<WebEncodedCatalogImage>(Widths.Length);
        try
        {
            using var image = Image.FromBinaryData(source);
            if (image.Size.Width <= Widths[0] || image.Size.Width > ImageFileBoundary.MaxDimension ||
                image.Size.Height is <= 0 or > ImageFileBoundary.MaxDimension)
                return variants;

            ReportPdf.Configure(configuration);
            foreach (int width in Widths)
            {
                if (width >= image.Size.Width) break;
                token.ThrowIfCancellationRequested();
                int scaledHeight = image.Size.Height * width + image.Size.Width / 2;
                int height = Math.Max(1, scaledHeight / image.Size.Width);
                byte[] bytes = Document.Create(document => document.Page(page =>
                {
                    page.Size(width, height);
                    page.Content().Image(image).FitArea();
                })).GenerateImages(new ImageGenerationSettings
                {
                    ImageFormat = ImageFormat.Webp,
                    UseTransparentBackground = true,
                    ImageCompressionQuality = ImageCompressionQuality.High,
                    RasterDpi = 72,
                }).Single();
                if (bytes.Length < source.Length &&
                    ImageFileBoundary.Detect(bytes, WebProductImages.MaxBytes, allowWebp: true) == WebProductImages.VariantContentType)
                    variants.Add(new WebEncodedCatalogImage(width, height, bytes));
            }
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or DocumentDrawingException or
            DocumentLayoutException or DocumentComposeException)
        {
            logger.LogWarning(error, "Catalog WebP encoding stopped. The original image remains available.");
        }

        return variants;
    }
}
