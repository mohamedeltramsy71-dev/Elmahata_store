using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Printing;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The logo of a receipt template.</summary>
[Collection(DatabaseTestGroup.Name)]
public class PrintProfileLogoTests : PrintProfileTestBase
{
    private static readonly byte[] PngHead = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOwCUgBAAG8APHU9lxzAAAAAElFTkSuQmCC");
    private static readonly byte[] JpegHead = Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDi6KKK7DkP/9k=");

    public PrintProfileLogoTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Png_logo_is_stored_and_read_back()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        var picture = Picture(PngHead, 1000);

        using var uploaded = await UploadAsync(client, id, picture);
        using var read = await client.GetAsync($"{Profiles}/{Text(id)}/logo", Token);

        uploaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(uploaded)).GetProperty("receipt").GetProperty("hasLogo").GetBoolean().ShouldBeTrue();
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        read.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("image/png");
        (await read.Content.ReadAsByteArrayAsync(Token)).ShouldBe(picture);
    }

    [Fact]
    public async Task Jpeg_logo_replaces_the_old_one()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        using var first = await UploadAsync(client, id, Picture(PngHead, 100));
        var picture = Picture(JpegHead, 100);

        using var second = await UploadAsync(client, id, picture);
        using var read = await client.GetAsync($"{Profiles}/{Text(id)}/logo", Token);

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        read.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("image/jpeg");
        (await read.Content.ReadAsByteArrayAsync(Token)).ShouldBe(picture);
    }

    [Fact]
    public async Task Recording_a_logo_never_keeps_the_picture()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        var picture = Picture(PngHead, 500);

        using var uploaded = await UploadAsync(client, id, picture);
        using var details = await client.GetAsync($"{Profiles}/{Text(id)}", Token);

        var record = (await RecordsAsync(ActivityActions.PrintProfileLogoChanged)).ShouldHaveSingleItem();
        record.EntityId.ShouldBe(Text(id));
        var values = record.NewValues.ShouldNotBeNull();
        values.ShouldContain("image/png");
        values.ShouldContain($"\"sizeBytes\":{picture.Length}");
        values.ShouldNotContain(Convert.ToBase64String(picture));
        (await details.Content.ReadAsStringAsync(Token)).ShouldNotContain(Convert.ToBase64String(picture));
        foreach (var other in await RecordsAsync(ActivityActions.PrintProfileCreated))
        {
            other.NewValues.ShouldNotBeNull().ShouldNotContain("iVBOR");
        }
    }

    [Fact]
    public async Task Only_png_and_jpeg_are_accepted_whatever_the_name()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        var gif = "GIF89a"u8.ToArray();
        var text = "not a picture"u8.ToArray();

        using var first = await UploadAsync(client, id, Picture(gif, 100), "logo.png");
        using var second = await UploadAsync(client, id, text, "logo.jpg");

        await ShouldRefuseFieldAsync(first, "file");
        await ShouldRefuseFieldAsync(second, "file");
        using var read = await client.GetAsync($"{Profiles}/{Text(id)}/logo", Token);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Logo_may_be_200_kilobytes_but_not_more()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var big = await UploadAsync(client, id, Picture(PngHead, PrintLogoFile.MaxBytes + 1));
        using var edge = await UploadAsync(client, id, Picture(PngHead, PrintLogoFile.MaxBytes));

        await ShouldRefuseFieldAsync(big, "file");
        edge.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Logo_needs_a_file()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        using var content = new MultipartFormDataContent { { new StringContent("x"), "other" } };

        using var none = await client.PutAsync(new Uri($"{Profiles}/{Text(id)}/logo", UriKind.Relative), content, Token);
        using var empty = await UploadAsync(client, id, []);

        await ShouldRefuseFieldAsync(none, "file");
        await ShouldRefuseFieldAsync(empty, "file");
    }

    [Fact]
    public async Task Label_template_has_no_logo()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, LabelBody(), "BarcodeLabel");

        using var response = await UploadAsync(client, id, Picture(PngHead, 100));

        await ShouldRefuseFieldAsync(response, "profile");
    }

    [Fact]
    public async Task Removing_the_logo_also_stops_showing_it()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        using var uploaded = await UploadAsync(client, id, Picture(PngHead, 100));
        using var shown = await PutAsync(client, id, ReceiptBody(showLogo: true));

        using var removed = await client.DeleteAsync($"{Profiles}/{Text(id)}/logo", Token);
        using var read = await client.GetAsync($"{Profiles}/{Text(id)}/logo", Token);
        using var again = await client.DeleteAsync($"{Profiles}/{Text(id)}/logo", Token);

        shown.StatusCode.ShouldBe(HttpStatusCode.OK);
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var receipt = (await BodyAsync(removed)).GetProperty("receipt");
        receipt.GetProperty("hasLogo").GetBoolean().ShouldBeFalse();
        receipt.GetProperty("showLogo").GetBoolean().ShouldBeFalse();
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.PrintProfileLogoRemoved)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Showing_the_logo_needs_a_logo()
    {
        using var client = await OwnerClientAsync();

        using var created = await PostAsync(client, ReceiptBody(showLogo: true), "Receipt");
        var id = await CreatedAsync(client, ReceiptBody("B"), "Receipt");
        using var updated = await PutAsync(client, id, ReceiptBody("B", showLogo: true));
        using var uploaded = await UploadAsync(client, id, Picture(PngHead, 100));
        using var accepted = await PutAsync(client, id, ReceiptBody("B", showLogo: true));

        await ShouldRefuseFieldAsync(created, "receipt.showLogo");
        await ShouldRefuseFieldAsync(updated, "receipt.showLogo");
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Editing_the_template_keeps_its_logo()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        var picture = Picture(PngHead, 100);
        using var uploaded = await UploadAsync(client, id, picture);

        using var edited = await PutAsync(client, id, ReceiptBody("Renamed", copies: 2));
        using var read = await client.GetAsync($"{Profiles}/{Text(id)}/logo", Token);

        (await BodyAsync(edited)).GetProperty("receipt").GetProperty("hasLogo").GetBoolean().ShouldBeTrue();
        (await read.Content.ReadAsByteArrayAsync(Token)).ShouldBe(picture);
    }

    [Fact]
    public async Task Unknown_template_has_no_logo()
    {
        using var client = await OwnerClientAsync();

        using var read = await client.GetAsync($"{Profiles}/999999/logo", Token);
        using var uploaded = await UploadAsync(client, 999_999, Picture(PngHead, 10));
        using var removed = await client.DeleteAsync($"{Profiles}/999999/logo", Token);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        removed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Logo_needs_the_settings_permissions_and_the_own_branch()
    {
        using var owner = await OwnerClientAsync();
        var other = await AddBranchAsync("Damietta");
        var foreign = await CreatedAsync(owner, ReceiptBody("Foreign"), "Receipt", other);
        var own = await CreatedAsync(owner, ReceiptBody("Own"), "Receipt");
        using var viewer = await StaffClientAsync(null, "Settings.View");
        using var editor = await StaffClientAsync(null, "Settings.View", "Settings.Update");

        using var denied = await UploadAsync(viewer, own, Picture(PngHead, 10));
        using var hidden = await UploadAsync(editor, foreign, Picture(PngHead, 10));
        using var allowed = await UploadAsync(editor, own, Picture(PngHead, 10));
        using var readHidden = await viewer.GetAsync($"{Profiles}/{Text(foreign)}/logo", Token);

        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        readHidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static byte[] Picture(byte[] head, int length)
    {
        if (!ReferenceEquals(head, PngHead))
            return ReferenceEquals(head, JpegHead) ? head.ToArray() : head.Concat(new byte[Math.Max(0, length - head.Length)]).ToArray();
        if (length < head.Length + 20) return head.ToArray();
        // Pad with a legitimate ancillary text chunk before IEND, preserving exact size tests.
        int payload = length - head.Length - 12;
        var result = new byte[length];
        int index = head.Length - 12;
        head.AsSpan(0, index).CopyTo(result);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(index), payload);
        "tEXt"u8.CopyTo(result.AsSpan(index + 4));
        "Comment"u8.CopyTo(result.AsSpan(index + 8));
        result.AsSpan(index + 16, payload - 8).Fill((byte)'x');
        uint crc = uint.MaxValue;
        foreach (byte value in result.AsSpan(index + 4, payload + 4))
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320U : crc >> 1;
        }
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(index + 8 + payload), ~crc);
        head.AsSpan(index).CopyTo(result.AsSpan(length - 12));
        return result;
    }

    private static Task<HttpResponseMessage> UploadAsync(
        HttpClient client,
        int id,
        byte[] content,
        string fileName = "logo.png")
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var form = new MultipartFormDataContent { { file, "file", fileName } };

        return client.PutAsync(new Uri($"{Profiles}/{Text(id)}/logo", UriKind.Relative), form, Token);
    }
}
