namespace Elmahata.Application.Printing;

/// <summary>A receipt logo as stored, and the type of picture it is.</summary>
public sealed record PrintLogo(byte[] Content, string ContentType);

/// <summary>What a logo file may be. The type is known from the file itself, not from its name.</summary>
public static class PrintLogoFile
{
    public const int MaxBytes = 200 * 1024;

    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    /// <summary>The type of the picture, or null when it is neither a PNG nor a JPEG.</summary>
    public static string? ContentTypeOf(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(PngSignature))
        {
            return Png;
        }

        return content.StartsWith(JpegSignature) ? Jpeg : null;
    }
}
