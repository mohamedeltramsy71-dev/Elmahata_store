using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ShippingDirectoryTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private const string Companies = "/api/v1/shipping-companies";
    private const string Governorates = "/api/v1/governorates";

    [Fact]
    public async Task Company_search_is_paginated_and_stale_updates_are_rejected()
    {
        using var owner = await OwnerClientAsync();
        var company = await CreateAsync(owner, " North Express ");
        await CreateAsync(owner, "North Freight");
        var path = $"{Companies}/{Text(company.Id)}";

        using var page = await owner.GetAsync($"{Companies}?search=north&pageSize=1", Token);
        var body = await BodyAsync(page);
        body.GetProperty("totalCount").GetInt32().ShouldBe(2);
        body.GetProperty("items").EnumerateArray().ShouldHaveSingleItem().GetProperty("name").GetString()
            .ShouldBe("North Express");

        using var updated = await owner.PutAsJsonAsync(path,
            new { company.Name, company.Phone, company.ContactName, isActive = false, company.RowVersion }, Token);
        updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(updated)).GetProperty("isActive").GetBoolean().ShouldBeFalse();

        using var stale = await owner.PutAsJsonAsync(path,
            new { name = "Changed", isActive = true, company.RowVersion }, Token);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stale)).ShouldBe("shipping_company_changed");

        using var active = await owner.GetAsync(Companies, Token);
        (await BodyAsync(active)).GetProperty("totalCount").GetInt32().ShouldBe(1);
        using var all = await owner.GetAsync($"{Companies}?includeInactive=true", Token);
        (await BodyAsync(all)).GetProperty("totalCount").GetInt32().ShouldBe(2);
        using var get = await owner.GetAsync(path, Token);
        (await BodyAsync(get)).GetProperty("isActive").GetBoolean().ShouldBeFalse();

        var log = (await RecordsAsync(ActivityActions.ShippingCompanyUpdated)).ShouldHaveSingleItem();
        log.NewValues.ShouldNotBeNull();
        log.NewValues.ShouldNotContain("01001234567");
        log.NewValues.ShouldNotContain("Contact Person");
    }

    [Fact]
    public async Task Duplicate_company_names_are_rejected_when_creating_or_renaming()
    {
        using var owner = await OwnerClientAsync();
        await CreateAsync(owner, "Express");
        var other = await CreateAsync(owner, "Other");

        using var duplicate = await owner.PostAsJsonAsync(Companies, new { name = "  EXPRESS  " }, Token);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(duplicate)).ShouldBe("shipping_company_name_taken");

        using var rename = await owner.PutAsJsonAsync($"{Companies}/{Text(other.Id)}",
            new { name = "express", isActive = true, other.RowVersion }, Token);
        rename.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await RecordsAsync(ActivityActions.ShippingCompanyUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Governorates_use_seeded_codes_and_require_permission()
    {
        using var owner = await OwnerClientAsync();
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Governorates.Where(row => row.Code == "CAIRO").ExecuteUpdateAsync(
                set => set.SetProperty(row => row.IsActive, false), Token);
        }

        var active = (await owner.GetFromJsonAsync<GovernorateDetails[]>(Governorates, Token)).ShouldNotBeNull();
        active.Length.ShouldBe(26);
        active.ShouldAllBe(row => row.IsActive);
        var all = (await owner.GetFromJsonAsync<GovernorateDetails[]>($"{Governorates}?includeInactive=true", Token)).ShouldNotBeNull();
        all.Single(row => row.Code == "CAIRO").IsActive.ShouldBeFalse();

        using var cashier = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));
        using var lookup = await cashier.GetAsync(Governorates, Token);
        using var create = await cashier.PostAsJsonAsync(Companies, new { name = "Forbidden" }, Token);
        lookup.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<ShippingCompanyDetails> CreateAsync(HttpClient owner, string name)
    {
        using var response = await owner.PostAsJsonAsync(Companies,
            new { name, phone = " 01001234567 ", contactName = " Contact Person " }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ShippingCompanyDetails>(Token)).ShouldNotBeNull();
    }
}
