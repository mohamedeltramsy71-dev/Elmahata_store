using System.Net;
using System.Net.Http.Json;
using Elmahata.Domain.Finance;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ExpenseCategoryTests(ApiFactory factory) : CatalogTestBase(factory)
{
    [Fact]
    public async Task Custom_category_can_be_archived_and_system_categories_are_protected()
    {
        const string url = "/api/v1/expense-categories";
        using var owner = await OwnerClientAsync();
        var payload = new { Name = "  Electricity  " };
        using var created = await PostAsync("expense-category-create", payload);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var category = await BodyAsync(created);
        int id = category.GetProperty("id").GetInt32();
        category.GetProperty("name").GetString().ShouldBe("Electricity");

        using var replay = await PostAsync("expense-category-create", payload);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt32().ShouldBe(id);
        using var duplicate = await PostAsync("expense-category-duplicate", new { Name = "electricity" });
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var archived = await owner.PutAsJsonAsync(url + $"/{id}",
            new { Name = "Utilities", IsActive = false }, Token);
        archived.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var active = await owner.GetAsync(url, Token);
        active.EnsureSuccessStatusCode();
        (await BodyAsync(active)).EnumerateArray().ShouldNotContain(c => c.GetProperty("id").GetInt32() == id);
        using var history = await owner.GetAsync(url + "?includeInactive=true", Token);
        history.EnsureSuccessStatusCode();
        var retained = (await BodyAsync(history)).EnumerateArray().Single(c => c.GetProperty("id").GetInt32() == id);
        retained.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        retained.GetProperty("name").GetString().ShouldBe("Utilities");

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var fees = await db.ExpenseCategories.IgnoreQueryFilters()
            .SingleAsync(c => c.SystemKind == ExpenseKind.TransferFee, Token);
        using var refused = await owner.PutAsJsonAsync(url + $"/{fees.Id}",
            new { fees.Name, IsActive = false }, Token);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        async Task<HttpResponseMessage> PostAsync(string key, object body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            return await owner.SendAsync(request, Token);
        }
    }
}
