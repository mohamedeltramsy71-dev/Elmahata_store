using Elmahata.Application.WebStore;
using Elmahata.Application.Common;
using Microsoft.Extensions.Configuration;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Elmahata.Infrastructure.Exports;

public sealed class WebProofImageSanitizer(IConfiguration configuration) : IWebProofImageSanitizer
{
    public byte[]? Sanitize(byte[] bytes)
    {
        if (ImageFileBoundary.Detect(bytes, WebPaymentProofs.MaxImageBytes) is null)
            return null;
        ReportPdf.Configure(configuration);
        try
        {
            using var image = Image.FromBinaryData(bytes);
            if (image.Size.Width is <= 0 or > ImageFileBoundary.MaxDimension ||
                image.Size.Height is <= 0 or > ImageFileBoundary.MaxDimension ||
                (long)image.Size.Width * image.Size.Height > ImageFileBoundary.MaxPixels) return null;
            var settings = new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 72 };
            // Rendering into a new image keeps the visible transfer evidence without copying file metadata.
            return Document.Create(document => document.Page(page =>
            {
                page.Size(image.Size.Width, image.Size.Height);
                page.Content().Image(image).FitArea();
            })).GenerateImages(settings).Single();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            DocumentDrawingException or DocumentLayoutException or DocumentComposeException)
        {
            return null;
        }
    }
}
