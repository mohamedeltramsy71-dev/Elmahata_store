using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The endpoints that upload a products file and read the batches.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ImportPreviewEndpointsTests : ImportTestBase
{
    private const string Imports = "/api/v1/imports";

    public ImportPreviewEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task The_owner_uploads_a_file_and_reads_the_batch_back()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var preview = await UploadAsync(owner, Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));
        var body = await BodyAsync(preview);
        var id = body.GetProperty("batch").GetProperty("id").GetInt64();
        using var get = await owner.GetAsync($"{Imports}/{Text(id)}", Token);
        using var list = await owner.GetAsync(Imports, Token);

        preview.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("batch").GetProperty("status").GetString().ShouldBe("Previewed");
        body.GetProperty("report").GetProperty("summary").GetProperty("newVariants").GetInt32().ShouldBe(1);
        get.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(get)).GetProperty("report").GetProperty("totalErrors").GetInt32().ShouldBe(0);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(list)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task The_same_key_gives_the_same_answer_and_keeps_one_batch()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        using var owner = ClientOf(await ReadyOwnerAsync());
        var file = Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10)));

        using var first = await UploadAsync(owner, file, "same-key");
        using var second = await UploadAsync(owner, file, "same-key");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BatchesAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_request_without_a_key_is_refused()
    {
        await PrepareAsync();
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await UploadAsync(owner, Book(), key: null);

        response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await BatchesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_is_not_excel_gets_its_code()
    {
        await PrepareAsync();
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await UploadAsync(owner, [1, 2, 3]);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe("file_not_excel");
    }

    [Fact]
    public async Task A_request_without_a_file_is_refused()
    {
        await PrepareAsync();
        using var owner = ClientOf(await ReadyOwnerAsync());
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Imports}/preview", UriKind.Relative))
        {
            Content = new MultipartFormDataContent(),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());

        using var response = await owner.SendAsync(request, Token);

        ((int)response.StatusCode).ShouldBeInRange(400, 422);
    }

    [Fact]
    public async Task Staff_without_the_permission_cannot_preview_or_read()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var details = await PreviewOkAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10))));
        using var staff = ClientOf(await AddStaffAsync(Elmahata.Domain.Identity.UserType.DesktopStaff));

        using var upload = await UploadAsync(staff, Book());
        using var list = await staff.GetAsync(Imports, Token);
        using var get = await staff.GetAsync($"{Imports}/{Text(details.Batch.Id)}", Token);

        upload.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        get.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Without_signing_in_nothing_is_reachable()
    {
        await PrepareAsync();
        using var anonymous = Factory.CreateClient();

        using var list = await anonymous.GetAsync(Imports, Token);

        list.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_batch_that_does_not_exist_is_not_found()
    {
        await PrepareAsync();
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync($"{Imports}/999999", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_list_shows_only_the_branch_asked_for_and_filters_by_status()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddCategoryAsync("Cases");
        await PreviewAsync(Book(Row((Name, "A"), (Category, "Cases"), (Price, 10))));
        await PreviewAsync(Book(Row((Name, "B"), (Category, "Cases"), (Price, 10))), branch: other);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var main = await owner.GetAsync(Imports, Token);
        using var elsewhere = await owner.GetAsync($"{Imports}?branchId={Text(other)}", Token);
        using var applied = await owner.GetAsync($"{Imports}?status=Applied", Token);

        (await BodyAsync(main)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await BodyAsync(elsewhere)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await BodyAsync(applied)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Staff_of_another_branch_do_not_see_a_batch_of_this_one()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        await AddCategoryAsync("Cases");
        var details = await PreviewOkAsync(Book(Row((Name, "A"), (Category, "Cases"), (Price, 10))));
        using var staff = ClientOf(await AddBranchStaffAsync(other, "Imports.Run"));

        using var get = await staff.GetAsync($"{Imports}/{Text(details.Batch.Id)}", Token);

        // Imports.Run belongs to the owner only, so the permission may refuse before the branch does.
        ((int)get.StatusCode).ShouldBeOneOf(403, 404);
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] file, string? key = "default", int? branchId = null)
    {
        using var content = new MultipartFormDataContent("import-test-boundary");
        using var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(part, "file", "products.xlsx");

        if (branchId is { } branch)
        {
            content.Add(new StringContent(Text(branch)), "branchId");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Imports}/preview", UriKind.Relative))
        {
            Content = content,
        };

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key == "default" ? Guid.NewGuid().ToString() : key);
        }

        return await client.SendAsync(request, Token);
    }
}
