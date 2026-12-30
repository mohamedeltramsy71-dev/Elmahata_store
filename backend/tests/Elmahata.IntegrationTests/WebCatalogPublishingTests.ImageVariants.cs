using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Elmahata.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuestPDF.Infrastructure;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    [Fact]
    public async Task Catalog_WebP_variants_follow_original_visibility_and_lifetime()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (product, available, _, _) = await ArrangeProductAsync();
        using var admin = Factory.CreateClient();
        using var shopper = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var category = await CreateCategoryAsync(admin, "webp-variants");
        var listing = await CreatePublishedAsync(admin, new WebListingRequest
        {
            ProductId = product, CategoryId = category.Id, Slug = "webp-variants",
            Title = "Image variants", VariantIds = [available],
        });

        byte[] source = CreateCatalogVariantPng(1440, 288);
        using var uploaded = await UploadAsync(admin, listing.Id, listing.Variants.Single().ListingVariantId, source);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.OK, await uploaded.Content.ReadAsStringAsync(Token));
        var photo = (await uploaded.Content.ReadFromJsonAsync<WebProductImageDetails>(Token)).ShouldNotBeNull();
        var gallery = (await shopper.GetFromJsonAsync<WebProductImageDetails[]>(
            PublicProducts + $"/{listing.Id}/images", Token)).ShouldNotBeNull();
        var existing = gallery.Single(row => row.Id != photo.Id);
        existing.WebpVariants.ShouldNotBeNull().ShouldBeEmpty();
        string oldPath = $"/api/v1/store/images/{existing.Id}";
        using var oldImage = await shopper.GetAsync(oldPath, Token);
        oldImage.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var oldVariant = await shopper.GetAsync(oldPath + "/variants/320", Token);
        oldVariant.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var sizes = gallery.Single(row => row.Id == photo.Id).WebpVariants.ShouldNotBeNull();
        sizes.ShouldBe(new[] { new WebCatalogImageSize(320, 64), new(640, 128), new(1280, 256) });
        string originalPath = $"/api/v1/store/images/{photo.Id}";
        using var original = await shopper.GetAsync(originalPath, Token);
        original.StatusCode.ShouldBe(HttpStatusCode.OK);
        original.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        (await original.Content.ReadAsByteArrayAsync(Token)).AsSpan().SequenceEqual(source).ShouldBeTrue();

        string variantPath = originalPath + "/variants/320";
        using var variant = await shopper.GetAsync(variantPath, Token);
        variant.StatusCode.ShouldBe(HttpStatusCode.OK);
        variant.Content.Headers.ContentType!.MediaType.ShouldBe("image/webp");
        variant.Headers.CacheControl!.Public.ShouldBeTrue();
        variant.Headers.CacheControl.NoCache.ShouldBeTrue();
        var tag = variant.Headers.ETag.ShouldNotBeNull();
        tag.ShouldNotBe(original.Headers.ETag);
        byte[] webp = await variant.Content.ReadAsByteArrayAsync(Token);
        webp.Length.ShouldBeLessThan(source.Length);
        ImageFileBoundary.Detect(webp, WebProductImages.MaxBytes, allowWebp: true).ShouldBe("image/webp");
        using var decoded = Image.FromBinaryData(webp);
        decoded.Size.Width.ShouldBe(320);
        decoded.Size.Height.ShouldBe(64);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, variantPath);
        conditional.Headers.IfNoneMatch.Add(tag);
        using var cached = await shopper.SendAsync(conditional, Token);
        cached.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        cached.Headers.ETag.ShouldBe(tag);
        (await cached.Content.ReadAsByteArrayAsync(Token)).ShouldBeEmpty();
        using var unavailableSize = await shopper.GetAsync(originalPath + "/variants/400", Token);
        unavailableSize.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        long media = await db.WebProductImages.IgnoreQueryFilters().Where(row => row.Id == photo.Id)
            .Select(row => row.MediaId).SingleAsync(Token);
        (await db.WebCatalogImageVariants.IgnoreQueryFilters().CountAsync(row => row.MediaId == media, Token)).ShouldBe(3);
        using var hidden = await admin.DeleteAsync(AdminProducts + $"/{listing.Id}", Token);
        hidden.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var hiddenRequest = new HttpRequestMessage(HttpMethod.Get, variantPath);
        hiddenRequest.Headers.IfNoneMatch.Add(tag);
        using var hiddenVariant = await shopper.SendAsync(hiddenRequest, Token);
        hiddenVariant.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        hiddenVariant.Headers.CacheControl!.NoStore.ShouldBeTrue();

        using var deleted = await admin.DeleteAsync(AdminProducts + $"/{listing.Id}/images/{photo.Id}", Token);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await db.WebCatalogImageVariants.IgnoreQueryFilters().AnyAsync(row => row.MediaId == media, Token)).ShouldBeFalse();
    }

    private static byte[] CreateCatalogVariantPng(int width, int height)
    {
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk("IHDR"u8, header);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.NoCompression, leaveOpen: true))
        {
            byte[] row = new byte[1 + 4 * width];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int offset = 1 + 4 * x;
                    row[offset] = (byte)(120 + (x / 24) % 120);
                    row[offset + 1] = (byte)(60 + (y / 12) % 150);
                    row[offset + 2] = 80;
                    row[offset + 3] = 160;
                }
                zlib.Write(row);
            }
        }
        WriteChunk("IDAT"u8, compressed.ToArray());
        WriteChunk("IEND"u8, []);
        return png.ToArray();

        void WriteChunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            png.Write(number);
            int start = (int)png.Position;
            png.Write(type);
            png.Write(data);
            uint crc = uint.MaxValue;
            foreach (byte value in png.GetBuffer().AsSpan(start, 4 + data.Length))
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320U : crc >> 1;
            }
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            png.Write(number);
        }
    }
}
