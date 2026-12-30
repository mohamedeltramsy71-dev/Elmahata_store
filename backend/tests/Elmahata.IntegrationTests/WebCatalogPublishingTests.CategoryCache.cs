using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.WebStore;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    [Fact]
    public async Task Public_category_cache_refreshes_on_both_hosts_and_follows_active_branch()
    {
        const string publicCategories = "/api/v1/store/categories";
        const string settings = "/api/v1/web-admin/settings/branches";

        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        int branch = await EnableStoreAsync();
        int otherBranch = await AddBranchAsync();
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var original = await CreateCategoryAsync(admin, "main-category");
        var sibling = await CreateCategoryAsync(admin, "existing-slug");

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var foreign = new WebCategory { BranchId = otherBranch, Name = "Other branch", Slug = original.Slug };
        db.WebCategories.Add(foreign);
        await db.SaveChangesAsync(Token);

        await using var secondHost = new ApiFactory();
        using var first = Factory.CreateClient();
        using var second = secondHost.CreateClient();
        await ForBoth(items => items.Select(row => row.Id).ShouldBe(new[] { original.Id, sibling.Id }));
        await ForBoth(items => items.Select(row => row.Id).ShouldBe(new[] { original.Id, sibling.Id }));

        using (var changed = await admin.PutAsJsonAsync(AdminCategories + $"/{original.Id}", Category("renamed-category"), Token))
            changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ForBoth(items => items.Single(row => row.Id == original.Id).Slug.ShouldBe("renamed-category"));

        using (var rejected = await admin.PutAsJsonAsync(AdminCategories + $"/{original.Id}", Category(sibling.Slug), Token))
        {
            rejected.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>(Token);
            problem.GetProperty("code").GetString().ShouldBe("web_category_slug_used");
        }
        await ForBoth(items => items.Single(row => row.Id == original.Id).Slug.ShouldBe("renamed-category"));

        using (var hidden = await admin.DeleteAsync(AdminCategories + $"/{original.Id}", Token))
            hidden.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ForBoth(items => items.Single().Id.ShouldBe(sibling.Id));
        var staff = (await admin.GetFromJsonAsync<WebCategoryDetails[]>(AdminCategories, Token)).ShouldNotBeNull();
        staff.Single(row => row.Id == original.Id).IsActive.ShouldBeFalse();

        using (var activated = await admin.PostAsync(AdminCategories + $"/{original.Id}/activate", null, Token))
            activated.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ForBoth(items => items.Single(row => row.Id == original.Id).IsActive.ShouldBeTrue());
        var created = await CreateCategoryAsync(admin, "new-category");
        await ForBoth(items => items.Select(row => row.Id).ShouldBe(new[] { original.Id, sibling.Id, created.Id }));

        await SetStoreAsync(otherBranch, enabled: true);
        await ForBoth(items => items.Single().Id.ShouldBe(foreign.Id));
        await SetStoreAsync(otherBranch, enabled: false);
        foreach (var host in new[] { first, second })
        {
            using var unavailable = await host.GetAsync(publicCategories, Token);
            unavailable.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
        await SetStoreAsync(branch, enabled: true);
        await ForBoth(items => items.Select(row => row.Id).ShouldBe(new[] { original.Id, sibling.Id, created.Id }));

        async Task ForBoth(Action<WebCategoryDetails[]> verify)
        {
            foreach (var host in new[] { first, second })
            {
                using var response = await host.GetAsync(publicCategories, Token);
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
                response.Headers.CacheControl!.NoStore.ShouldBeTrue();
                var payload = (await response.Content.ReadFromJsonAsync<WebCategoryDetails[]>(Token)).ShouldNotBeNull();
                verify(payload);
            }
        }

        async Task SetStoreAsync(int branchId, bool enabled)
        {
            using var response = await admin.PutAsJsonAsync(settings + $"/{branchId}", new WebSettingsRequest(enabled, 1440), Token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }
}
