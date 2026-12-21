using System.Buffers.Binary;

namespace Elmahata.Application.WebStore;

/// <summary>Checks the supported image containers before storing them.</summary>
internal static class WebImageValidation
{
    internal const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxDimension = 4096;

    internal static string? Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 16 || bytes.Length > MaxBytes)
        {
            return null;
        }

        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            return IsPng(bytes) ? "image/png" : null;
        }

        return bytes[0] == 255 && bytes[1] == 216 && IsJpeg(bytes) ? "image/jpeg" : null;
    }

    private static bool IsPng(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 45 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) != 13 ||
            !ValidSize(BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadUInt32BigEndian(bytes[20..])))
        {
            return false;
        }

        bool hasData = false;
        for (int index = 33; index <= bytes.Length - 12;)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes[index..]);
            if (length > bytes.Length - index - 12)
            {
                return false;
            }

            var kind = bytes.Slice(index + 4, 4);
            index += 12 + (int)length;
            if (kind.SequenceEqual("IEND"u8))
            {
                return length == 0 && hasData && index == bytes.Length;
            }

            hasData |= length > 0 && kind.SequenceEqual("IDAT"u8);
        }

        return false;
    }

    private static bool IsJpeg(ReadOnlySpan<byte> bytes)
    {
        if (bytes[^2] != 255 || bytes[^1] != 217)
        {
            return false;
        }

        bool sizeKnown = false;
        for (int index = 2; index < bytes.Length - 2;)
        {
            if (bytes[index++] != 255)
            {
                return false;
            }

            while (index < bytes.Length && bytes[index] == 255)
            {
                index++;
            }

            if (index >= bytes.Length - 2)
            {
                return false;
            }

            var marker = bytes[index++];
            uint length = BinaryPrimitives.ReadUInt16BigEndian(bytes[index..]);
            if (length < 2 || length > bytes.Length - index)
            {
                return false;
            }

            if (marker is 0xC0 or 0xC1 or 0xC2)
            {
                if (length < 8 || !ValidSize(BinaryPrimitives.ReadUInt16BigEndian(bytes[(index + 5)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(bytes[(index + 3)..])))
                {
                    return false;
                }

                sizeKnown = true;
            }

            if (marker == 0xDA)
            {
                return sizeKnown && length >= 6 && index + length < bytes.Length - 2;
            }

            index += (int)length;
        }

        return false;
    }

    private static bool ValidSize(uint width, uint height) =>
        width is > 0 and <= MaxDimension && height is > 0 and <= MaxDimension;
}
