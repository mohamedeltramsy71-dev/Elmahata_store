using System.Net;
using Elmahata.Application.Imports;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The download of the import template.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ImportTemplateEndpointTests : CatalogTestBase
{
    private const string Template = "/api/v1/imports/template";

    public ImportTemplateEndpointTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task The_owner_downloads_an_excel_file_the_import_can_read()
    {
        await SeedAsync();
        var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Template, Token);
        var bytes = await response.Content.ReadAsByteArrayAsync(Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType
            .ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        var disposition = response.Content.Headers.ContentDisposition!;
        (disposition.FileName + disposition.FileNameStar).ShouldContain("products-template.xlsx");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();

        using var scope = CreateScope();
        using var stream = new MemoryStream(bytes);
        var result = scope.ServiceProvider.GetRequiredService<IProductSheetReader>().Read(stream);
        result.IsFailure.ShouldBeFalse();
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Staff_without_the_import_permission_are_refused()
    {
        await SeedAsync();
        await ReadyOwnerAsync();
        var staff = ClientOf(await AddStaffAsync(UserType.DesktopStaff));

        using var response = await staff.GetAsync(Template, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
