using System.Buffers.Binary;
using System.IO.Compression;
using Elmahata.Application.Common;
using Elmahata.Application.Printing;
using Elmahata.Application.Suppliers;
using Elmahata.Infrastructure.Imports;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public sealed class UploadBoundaryTests
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOwCUgBAAG8APHU9lxzAAAAAElFTkSuQmCC";
    private const string Jpeg = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDi6KKK7DkP/9k=";
    private const string Webp = "UklGRjAAAABXRUJQVlA4ICQAAABQAQCdASoBAAEAAUAmJQBOgCgAAP7y635HYQ3YcuuLmyG8AAA=";

    [Fact]
    public void Genuine_static_formats_are_accepted_only_for_the_intended_purpose()
    {
        var png = Convert.FromBase64String(Png);
        var jpeg = Convert.FromBase64String(Jpeg);
        var webp = Convert.FromBase64String(Webp);
        PrintLogoFile.ContentTypeOf(png).ShouldBe("image/png");
        PrintLogoFile.ContentTypeOf(jpeg).ShouldBe("image/jpeg");
        PrintLogoFile.ContentTypeOf(webp).ShouldBeNull();
        SupplierIdentityImageFile.DetectContentType(webp).ShouldBe("image/webp");
        ImageFileBoundary.Detect(png, png.Length - 1).ShouldBeNull();
    }

    [Fact]
    public void Signature_only_truncated_trailing_and_corrupt_data_are_refused()
    {
        var png = Convert.FromBase64String(Png);
        var jpeg = Convert.FromBase64String(Jpeg);
        var webp = Convert.FromBase64String(Webp);
        PrintLogoFile.ContentTypeOf(png.AsSpan(0, 8)).ShouldBeNull();
        PrintLogoFile.ContentTypeOf(jpeg.AsSpan(0, 4)).ShouldBeNull();
        SupplierIdentityImageFile.DetectContentType(webp[..12]).ShouldBeNull();
        PrintLogoFile.ContentTypeOf(png.Concat(new byte[] { 1 }).ToArray()).ShouldBeNull();
        PrintLogoFile.ContentTypeOf(jpeg[..^2]).ShouldBeNull();
        png[30] ^= 1;
        PrintLogoFile.ContentTypeOf(png).ShouldBeNull();
    }

    [Fact]
    public void Excessive_png_and_jpeg_dimensions_are_refused()
    {
        var png = Convert.FromBase64String(Png);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), 4097);
        PrintLogoFile.ContentTypeOf(png).ShouldBeNull();
        var jpeg = Convert.FromBase64String(Jpeg);
        int sof = jpeg.AsSpan().IndexOf(new byte[] { 0xff, 0xc0 });
        sof.ShouldBeGreaterThan(0);
        BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(sof + 7), 4097);
        PrintLogoFile.ContentTypeOf(jpeg).ShouldBeNull();
    }

    [Fact]
    public void Workbook_archive_bounds_allow_small_archives_and_reject_duplicate_names()
    {
        WorkbookArchiveBoundary.Accept(Zip(false)).ShouldBeTrue();
        WorkbookArchiveBoundary.Accept(Zip(true)).ShouldBeFalse();
        WorkbookArchiveBoundary.Accept("not zip"u8.ToArray()).ShouldBeFalse();
    }

    [Fact]
    public void Workbook_archive_expanded_entry_limit_is_checked_before_loading()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("xl/worksheets/sheet1.xml").Open();
            var buffer = new byte[1024 * 1024];
            for (int i = 0; i < 65; i++) entry.Write(buffer);
        }
        WorkbookArchiveBoundary.Accept(stream.ToArray()).ShouldBeFalse();
    }

    private static byte[] Zip(bool duplicate)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("sheet.xml");
            if (duplicate) archive.CreateEntry("SHEET.xml");
        }
        return stream.ToArray();
    }
}
