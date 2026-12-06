using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.IntegrationTests;

/// <summary>Helpers of the tests that call the catalog endpoints.</summary>
public abstract class CatalogTestBase : AccessTest
{
    protected CatalogTestBase(ApiFactory factory)
        : base(factory)
    {
    }

    protected static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    protected static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await BodyAsync(response)).GetProperty("code").GetString();

    protected async Task<HttpClient> OwnerClientAsync()
    {
        await SeedAsync();

        return ClientOf(await ReadyOwnerAsync());
    }

    protected HttpClient ClientOf(User user)
    {
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    protected async Task AddProductAsync(int? categoryId = null, int? brandId = null, bool isActive = true)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Products.Add(new Product
        {
            Name = "Cover",
            CategoryId = categoryId,
            BrandId = brandId,
            IsActive = isActive,
        });
        await context.SaveChangesAsync(Token);
    }

    protected async Task<List<ActivityLog>> RecordsAsync(string action)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters()
            .Where(record => record.Action == action)
            .ToListAsync(Token);
    }
}
