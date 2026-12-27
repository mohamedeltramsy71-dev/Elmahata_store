using Elmahata.Application.Common;

namespace Elmahata.Application.Printing;

/// <summary>A receipt logo as stored, and the type of picture it is.</summary>
public sealed record PrintLogo(byte[] Content, string ContentType);

/// <summary>What a logo file may be. The type is known from the file itself, not from its name.</summary>
public static class PrintLogoFile
{
    public const int MaxBytes = 200 * 1024;

    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";

    public static string? ContentTypeOf(ReadOnlySpan<byte> content) =>
        ImageFileBoundary.Detect(content, MaxBytes);
}
