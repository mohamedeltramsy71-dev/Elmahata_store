using Elmahata.Application.Common;

namespace Elmahata.Application.Suppliers;

public enum IdentityImageSide : byte
{
    Front = 1,
    Back = 2,
}

public sealed record SupplierIdentityImageContent(byte[] Content, string ContentType);

/// <summary>Validates the image container, byte length and dimensions.</summary>
public static class SupplierIdentityImageFile
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public static string? DetectContentType(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return ImageFileBoundary.Detect(content, MaxBytes, allowWebp: true);
    }
}