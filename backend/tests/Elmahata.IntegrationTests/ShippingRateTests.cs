using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ShippingRateTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private const string Rates = "/api/v1/shipping-rates";
    private const string Companies = "/api/v1/shipping-companies";

    [Fact]
    public async Task Publishing_keeps_old_price_and_uses_one_boundary_for_each_pair()
    {
        using var owner = await OwnerClientAsync();
        var company = await CompanyAsync(owner, "Express");
        var other = await CompanyAsync(owner, "Freight");
        int governorate = await GovernorateAsync(owner);
        using var initial = await PublishAsync(owner, company.Id, governorate, 25m);
        var first = await RateAsync(initial);
        var boundary = Factory.Clock.UtcNow.AddHours(3);
        using var replacement = await PublishAsync(owner, company.Id, governorate, 40m, boundary);
        var second = await RateAsync(replacement);
        second.Id.ShouldNotBe(first.Id);
        second.EffectiveFromUtc.ShouldBe(boundary);

        using var separate = await PublishAsync(owner, other.Id, governorate, 0m);
        (await RateAsync(separate)).Amount.ShouldBe(0m);
        using var history = await owner.GetAsync($"{Rates}?companyId={company.Id}&governorateId={governorate}&pageSize=1", Token);
        var historyBody = await BodyAsync(history);
        historyBody.GetProperty("totalCount").GetInt32().ShouldBe(2);
        historyBody.GetProperty("items").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("id").GetInt64().ShouldBe(second.Id);

        var retained = (await owner.GetFromJsonAsync<ShippingRateDetails>($"{Rates}/{first.Id}", Token)).ShouldNotBeNull();
        retained.Amount.ShouldBe(25m);
        retained.EffectiveToUtc.ShouldBe(boundary);
        (await RecordsAsync(ActivityActions.ShippingRateSuperseded)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Stop_preserves_the_record_and_rejects_a_backdated_or_overlapping_price()
    {
        using var owner = await OwnerClientAsync();
        var company = await CompanyAsync(owner, "Local");
        int governorate = await GovernorateAsync(owner);
        using var published = await PublishAsync(owner, company.Id, governorate, 31.50m);
        var rate = await RateAsync(published);
        var cutoff = Factory.Clock.UtcNow.AddHours(3);
        using var stopped = await owner.PostAsJsonAsync($"{Rates}/{rate.Id}/stop", new { effectiveToUtc = cutoff }, Token);
        stopped.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(stopped)).GetProperty("effectiveToUtc").GetDateTime().ShouldBe(cutoff);

        using var retry = await owner.PostAsJsonAsync($"{Rates}/{rate.Id}/stop", new { effectiveToUtc = cutoff }, Token);
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.ShippingRateStopped)).ShouldHaveSingleItem();

        using var overlap = await PublishAsync(owner, company.Id, governorate, 38m, cutoff.AddMinutes(-1));
        overlap.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(overlap)).ShouldBe("shipping_rate_overlap");
        using var past = await PublishAsync(owner, company.Id, governorate, 38m, Factory.Clock.UtcNow.AddDays(-1));
        past.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(past)).ShouldBe("shipping_rate_start_in_past");
        using var newVersion = await PublishAsync(owner, company.Id, governorate, 38m, cutoff);
        (await RateAsync(newVersion)).EffectiveFromUtc.ShouldBe(cutoff);
    }

    [Fact]
    public async Task A_shared_effective_start_is_serialized_and_unprivileged_staff_cannot_publish()
    {
        using var owner = await OwnerClientAsync();
        var company = await CompanyAsync(owner, "Parallel");
        int governorate = await GovernorateAsync(owner);
        var start = Factory.Clock.UtcNow.AddHours(2);
        var responses = await Task.WhenAll(
            PublishAsync(owner, company.Id, governorate, 70m, start),
            PublishAsync(owner, company.Id, governorate, 75m, start));
        using var first = responses[0];
        using var second = responses[1];
        responses.Select(response => response.StatusCode).ShouldBe(
            new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, ignoreOrder: true);

        using var cashier = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));
        using var forbidden = await PublishAsync(cashier, company.Id, governorate, 80m, start.AddDays(1));
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<ShippingCompanyDetails> CompanyAsync(HttpClient owner, string name)
    {
        using var response = await owner.PostAsJsonAsync(Companies, new { name }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ShippingCompanyDetails>(Token)).ShouldNotBeNull();
    }

    private static async Task<int> GovernorateAsync(HttpClient owner)
    {
        var rows = (await owner.GetFromJsonAsync<GovernorateDetails[]>("/api/v1/governorates", Token)).ShouldNotBeNull();
        return rows.Single(row => row.Code == "CAIRO").Id;
    }

    private static Task<HttpResponseMessage> PublishAsync(HttpClient client, int companyId, int governorateId,
        decimal amount, DateTime? effectiveFromUtc = null) =>
        client.PostAsJsonAsync(Rates, new { companyId, governorateId, amount, effectiveFromUtc }, Token);

    private static async Task<ShippingRateDetails> RateAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ShippingRateDetails>(Token)).ShouldNotBeNull();
    }
}
