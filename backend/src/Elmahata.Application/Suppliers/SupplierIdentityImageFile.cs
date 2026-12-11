namespace Elmahata.Application.Suppliers;

public enum IdentityImageSide : byte
{
    Front = 1,
    Back = 2,
}

public sealed record SupplierIdentityImageContent(byte[] Content, string ContentType);

/// <summary>Validates uploaded ID card image size and magic bytes.</summary>
public static class SupplierIdentityImageFile
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static string? DetectContentType(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length >= 8
            && content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47
            && content[4] == 0x0D && content[5] == 0x0A && content[6] == 0x1A && content[7] == 0x0A)
        {
            return "image/png";
        }

        if (content.Length >= 3
            && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (content.Length >= 12
            && content[0] == 0x52 && content[1] == 0x49 && content[2] == 0x46 && content[3] == 0x46
            && content[8] == 0x57 && content[9] == 0x45 && content[10] == 0x42 && content[11] == 0x50)
        {
            return "image/webp";
        }

        return null;
    }
}