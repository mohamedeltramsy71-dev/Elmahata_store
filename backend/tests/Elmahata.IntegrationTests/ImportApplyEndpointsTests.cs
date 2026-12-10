using System.Net;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The endpoint that applies a previewed file.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ImportApplyEndpointsTests : ImportTestBase
{
    private const string Imports = "/api/v1/imports";

    public ImportApplyEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task The_owner_applies_a_file_and_a_second_apply_is_refused()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = (await PreviewOkAsync(Book(
            Row((Name, "Case"), (Category, "Cases"), (Price, 10), (Cost, 2), (Qty, 3), (Barcode, "B1"))))).Batch.Id;
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var first = await PostAsync(owner, $"{Imports}/{Text(id)}/apply");
        using var second = await PostAsync(owner, $"{Imports}/{Text(id)}/apply");
        using var detail = await owner.GetAsync($"{Imports}/{Text(id)}", Token);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(first);
        body.GetProperty("batch").GetProperty("status").GetString().ShouldBe("Applied");
        body.GetProperty("summary").GetProperty("newVariants").GetInt32().ShouldBe(1);
        body.GetProperty("summary").GetProperty("openingQuantity").GetInt32().ShouldBe(3);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(second)).GetProperty("code").GetString().ShouldBe("import_already_applied");
        (await BodyAsync(detail)).GetProperty("batch").GetProperty("status").GetString().ShouldBe("Applied");
    }

    [Fact]
    public async Task Missing_names_need_createMissing_in_the_request()
    {
        await PrepareAsync();
        var id = (await PreviewOkAsync(Book(Row((Name, "Case"), (Category, "New"), (Price, 10), (Barcode, "B1"))))).Batch.Id;
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var refused = await PostAsync(owner, $"{Imports}/{Text(id)}/apply");
        using var applied = await PostAsync(owner, $"{Imports}/{Text(id)}/apply?createMissing=true");

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(refused)).GetProperty("code").GetString().ShouldBe("import_has_missing");
        applied.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(applied)).GetProperty("created").GetProperty("categories").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_refused_apply_leaves_the_batch_previewed()
    {
        await PrepareAsync();
        var id = (await PreviewOkAsync(Book(Row((Name, "Case"), (Category, "New"), (Price, 10), (Barcode, "B1"))))).Batch.Id;
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var refused = await PostAsync(owner, $"{Imports}/{Text(id)}/apply");

        refused.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await BatchesAsync()).Single().Status.ShouldBe(Elmahata.Domain.Imports.ImportStatus.Previewed);
    }

    [Fact]
    public async Task Apply_needs_the_permission_a_key_and_a_batch()
    {
        await PrepareAsync();
        await AddCategoryAsync("Cases");
        var id = (await PreviewOkAsync(Book(Row((Name, "Case"), (Category, "Cases"), (Price, 10), (Barcode, "B1"))))).Batch.Id;
        using var owner = ClientOf(await ReadyOwnerAsync());
        using var staff = ClientOf(await AddStaffAsync(UserType.DesktopStaff));

        using var forbidden = await PostAsync(staff, $"{Imports}/{Text(id)}/apply");
        using var keyless = await PostAsync(owner, $"{Imports}/{Text(id)}/apply", key: null);
        using var missing = await PostAsync(owner, $"{Imports}/999999/apply");

        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        keyless.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await BatchesAsync()).Single().Status.ShouldBe(Elmahata.Domain.Imports.ImportStatus.Previewed);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string? key = "default")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative));

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key == "default" ? Guid.NewGuid().ToString() : key);
        }

        return await client.SendAsync(request, Token);
    }
}
