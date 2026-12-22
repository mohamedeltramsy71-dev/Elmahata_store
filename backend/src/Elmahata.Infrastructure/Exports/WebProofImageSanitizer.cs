using Elmahata.Application.WebStore;
using Microsoft.Extensions.Configuration;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Elmahata.Infrastructure.Exports;

public sealed class WebProofImageSanitizer(IConfiguration configuration) : IWebProofImageSanitizer
{
    public byte[]? Sanitize(byte[] bytes)
    {
        ReportPdf.Configure(configuration);
        try
        {
            using var image = Image.FromBinaryData(bytes);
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
