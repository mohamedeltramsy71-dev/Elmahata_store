using System.Buffers.Binary;
using System.IO.Compression;

namespace Elmahata.Application.Common;

/// <summary>Bounded container preflight, not a replacement for a maintained image decoder.</summary>
public static class ImageFileBoundary
{
    public const int MaxDimension = 4096;
    public const long MaxPixels = 16_777_216;
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static string? Detect(ReadOnlySpan<byte> bytes, int maxBytes, bool allowWebp = false)
    {
        if (bytes.Length < 16 || bytes.Length > maxBytes) return null;
        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return IsPng(bytes) ? "image/png" : null;
        if (bytes[0] == 255 && bytes[1] == 216)
            return IsJpeg(bytes) ? "image/jpeg" : null;
        return allowWebp && IsWebp(bytes) ? "image/webp" : null;
    }

    private static bool ValidSize(uint width, uint height) =>
        width is > 0 and <= MaxDimension && height is > 0 and <= MaxDimension &&
        (long)width * height <= MaxPixels;

    private static bool IsPng(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 45 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) != 13) return false;
        uint width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        var depth = bytes[24];
        var color = bytes[25];
        int channels = color switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        bool validDepth = color switch
        {
            0 => depth is 1 or 2 or 4 or 8 or 16,
            3 => depth is 1 or 2 or 4 or 8,
            2 or 4 or 6 => depth is 8 or 16,
            _ => false,
        };
        if (!ValidSize(width, height) || !validDepth || bytes[26] != 0 || bytes[27] != 0 || bytes[28] > 1)
            return false;

        using var compressed = new MemoryStream();
        bool endedData = false;
        bool hasData = false;
        for (int index = 8; index <= bytes.Length - 12;)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes[index..]);
            if (length > bytes.Length - index - 12) return false;
            int count = (int)length;
            var kind = bytes.Slice(index + 4, 4);
            var data = bytes.Slice(index + 8, count);
            if (Crc(bytes.Slice(index + 4, count + 4)) != BinaryPrimitives.ReadUInt32BigEndian(bytes[(index + 8 + count)..]))
                return false;
            if ((index != 8 && kind.SequenceEqual("IHDR"u8)) || kind.SequenceEqual("acTL"u8) ||
                kind.SequenceEqual("fcTL"u8) || kind.SequenceEqual("fdAT"u8)) return false;
            index += 12 + count;
            if (kind.SequenceEqual("IDAT"u8))
            {
                if (endedData) return false;
                compressed.Write(data);
                hasData = true;
            }
            else if (kind.SequenceEqual("IEND"u8))
            {
                return count == 0 && hasData && index == bytes.Length &&
                    ValidInflatedSize(compressed, ScanlineBytes(width, height, channels * depth, bytes[28] == 1));
            }
            else if (hasData) endedData = true;
        }
        return false;
    }

    private static long ScanlineBytes(uint width, uint height, int bits, bool interlaced)
    {
        static long Pass(long w, long h, int bits) => w == 0 || h == 0 ? 0 : h * (1 + (w * bits + 7) / 8);
        if (!interlaced) return Pass(width, height, bits);
        int[] x = [0, 4, 0, 2, 0, 1, 0], y = [0, 0, 4, 0, 2, 0, 1];
        int[] dx = [8, 8, 4, 4, 2, 2, 1], dy = [8, 8, 8, 4, 4, 2, 2];
        long total = 0;
        for (int i = 0; i < 7; i++)
        {
            long w = Math.Max(0L, (long)width - x[i] + dx[i] - 1) / dx[i];
            long h = Math.Max(0L, (long)height - y[i] + dy[i] - 1) / dy[i];
            total += Pass(w, h, bits);
        }
        return total;
    }

    private static bool ValidInflatedSize(MemoryStream compressed, long expected)
    {
        try
        {
            compressed.Position = 0;
            using var inflate = new ZLibStream(compressed, CompressionMode.Decompress);
            var buffer = new byte[8192];
            long total = 0;
            int read;
            while ((read = inflate.Read(buffer, 0, buffer.Length)) != 0)
            {
                total += read;
                if (total > expected) return false;
            }
            return total == expected;
        }
        catch (InvalidDataException) { return false; }
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? 0xedb88320U ^ (value >> 1) : value >> 1;
            table[i] = value;
        }
        return table;
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (var value in bytes) crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
        return ~crc;
    }

    private static bool IsJpeg(ReadOnlySpan<byte> bytes)
    {
        bool sizeKnown = false, hasScan = false, scanning = false;
        int index = 2;
        while (index < bytes.Length)
        {
            if (scanning)
            {
                while (index < bytes.Length && bytes[index] != 255) index++;
                if (index == bytes.Length) return false;
            }
            if (bytes[index++] != 255) return false;
            while (index < bytes.Length && bytes[index] == 255) index++;
            if (index == bytes.Length) return false;
            byte marker = bytes[index++];
            if (scanning && (marker == 0 || marker is >= 0xd0 and <= 0xd7)) continue;
            scanning = false;
            if (marker == 0xd9) return sizeKnown && hasScan && index == bytes.Length;
            if (marker == 0 || marker == 0xd8 || marker == 1 || marker is >= 0xd0 and <= 0xd7 ||
                index > bytes.Length - 2) return false;
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[index..]);
            if (length < 2 || length > bytes.Length - index) return false;
            // All SOF markers except DHT, JPG and DAC. Only baseline/extended/progressive supported.
            if (marker is >= 0xc0 and <= 0xcf && marker is not (0xc4 or 0xc8 or 0xcc))
            {
                if (sizeKnown || marker is not (0xc0 or 0xc1 or 0xc2) || length < 8 ||
                    !ValidSize(BinaryPrimitives.ReadUInt16BigEndian(bytes[(index + 5)..]),
                        BinaryPrimitives.ReadUInt16BigEndian(bytes[(index + 3)..]))) return false;
                sizeKnown = true;
            }
            // DNL can change height after the initial frame header.
            if (marker == 0xdc) return false;
            if (marker == 0xda)
            {
                if (!sizeKnown || length < 6 || index + length >= bytes.Length - 2) return false;
                hasScan = scanning = true;
            }
            index += length;
        }
        return false;
    }

    private static uint Read24(ReadOnlySpan<byte> bytes) => (uint)(bytes[0] | bytes[1] << 8 | bytes[2] << 16);

    private static bool IsWebp(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20 || !bytes[..4].SequenceEqual("RIFF"u8) ||
            !bytes.Slice(8, 4).SequenceEqual("WEBP"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) != bytes.Length - 8) return false;
        uint canvasWidth = 0, canvasHeight = 0, width = 0, height = 0;
        int index = 12;
        while (index <= bytes.Length - 8)
        {
            var kind = bytes.Slice(index, 4);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(index + 4)..]);
            if (size > bytes.Length - index - 8) return false;
            int count = (int)size;
            var data = bytes.Slice(index + 8, count);
            if (kind.SequenceEqual("ANIM"u8) || kind.SequenceEqual("ANMF"u8)) return false;
            if (kind.SequenceEqual("VP8X"u8))
            {
                if (index != 12 || count != 10 || (data[0] & 2) != 0) return false;
                canvasWidth = Read24(data[4..]) + 1;
                canvasHeight = Read24(data[7..]) + 1;
                if (!ValidSize(canvasWidth, canvasHeight)) return false;
            }
            else if (kind.SequenceEqual("VP8 "u8))
            {
                if (width != 0 || count < 10 || (data[0] & 1) != 0 || !data.Slice(3, 3).SequenceEqual(new byte[] { 0x9d, 1, 0x2a })) return false;
                width = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) & 0x3fff);
                height = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) & 0x3fff);
                if (!ValidSize(width, height)) return false;
            }
            else if (kind.SequenceEqual("VP8L"u8))
            {
                if (width != 0 || count < 5 || data[0] != 0x2f) return false;
                uint packed = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
                if ((packed >> 29) != 0) return false;
                width = (packed & 0x3fff) + 1;
                height = ((packed >> 14) & 0x3fff) + 1;
                if (!ValidSize(width, height)) return false;
            }
            index += 8 + count + (count & 1);
        }
        return index == bytes.Length && ValidSize(width, height) &&
            (canvasWidth == 0 || (canvasWidth == width && canvasHeight == height));
    }
}
