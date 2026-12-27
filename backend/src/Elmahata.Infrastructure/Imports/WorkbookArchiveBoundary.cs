using System.IO.Compression;

namespace Elmahata.Infrastructure.Imports;

public static class WorkbookArchiveBoundary
{
    public const int MaxEntries = 4096;
    public const long MaxEntryBytes = 64L * 1024 * 1024;
    public const long MaxExpandedBytes = 128L * 1024 * 1024;

    public static bool Accept(byte[] bytes)
    {
        try
        {
            using var input = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(input, ZipArchiveMode.Read);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntries) return false;
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long declared = 0;
            foreach (var entry in archive.Entries)
            {
                if (!paths.Add(entry.FullName) || entry.Length < 0 || entry.Length > MaxEntryBytes ||
                    entry.Length > MaxExpandedBytes - declared) return false;
                declared += entry.Length;
            }
            var buffer = new byte[81920];
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                using var part = entry.Open();
                long count = 0;
                int read;
                while ((read = part.Read(buffer, 0, buffer.Length)) != 0)
                {
                    count += read;
                    total += read;
                    if (count > entry.Length || total > MaxExpandedBytes) return false;
                }
                if (count != entry.Length) return false;
            }
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException)
        {
            return false;
        }
    }
}
