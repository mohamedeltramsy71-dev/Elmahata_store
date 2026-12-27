using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    [Fact]
    public async Task Discovery_sort_is_restricted_to_the_defined_choices()
    {
        await SeedAsync();
        await EnableStoreAsync();
        using var shopper = Factory.CreateClient();
        foreach (var sort in new[] { "Relevance", "Featured", "PriceAscending", "PriceDescending", "BestSelling" })
        {
            using var accepted = await shopper.GetAsync(PublicProducts + "?sort=" + sort, Token);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await accepted.Content.ReadFromJsonAsync<PagedResult<WebCatalogProduct>>(Token))!.Items.ShouldBeEmpty();
        }
        foreach (var sort in new[] { "UnknownSort", "999", "Title DESC" })
        {
            using var rejected = await shopper.GetAsync(PublicProducts + "?sort=" + Uri.EscapeDataString(sort), Token);
            rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
        using var unchanged = await shopper.GetAsync(PublicProducts, Token);
        unchanged.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await unchanged.Content.ReadFromJsonAsync<PagedResult<WebCatalogProduct>>(Token))!.Items.ShouldBeEmpty();
    }
}
