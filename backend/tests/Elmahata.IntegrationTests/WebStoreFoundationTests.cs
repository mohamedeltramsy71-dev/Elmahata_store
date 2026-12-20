using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class WebStoreFoundationTests(ApiFactory factory) : AccessTest(factory)
{
    [Fact]
    public async Task Only_owner_can_enable_store_and_change_future_hold_duration()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var staff = await AddStaffAsync(UserType.WebStaff);
        var (branchId, otherBranchId, _) = await ArrangeAsync();

        using var client = Factory.CreateClient();
        var path = $"/api/v1/web-admin/settings/branches/{branchId}";
        using var anonymous = await client.PutAsJsonAsync(path, new WebSettingsRequest(true, 60), Token);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await UseTokenAsync(client, staff);
        using var denied = await client.PutAsJsonAsync(path, new WebSettingsRequest(true, 60), Token);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await UseTokenAsync(client, owner);
        await using var scope = CreateScope();
        var configuration = scope.ServiceProvider.GetRequiredService<WebStoreConfiguration>();
        var original = (await configuration.NewHoldAsync(Token)).Value;
        using var updated = await client.PutAsJsonAsync(path, new WebSettingsRequest(true, 60), Token);
        updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        var next = (await configuration.NewHoldAsync(Token)).Value;
        (original.ExpiresAtUtc - original.SubmittedAtUtc).ShouldBe(TimeSpan.FromDays(1));
        (next.ExpiresAtUtc - next.SubmittedAtUtc).ShouldBe(TimeSpan.FromHours(1));

        using var switched = await client.PutAsJsonAsync($"/api/v1/web-admin/settings/branches/{otherBranchId}",
            new WebSettingsRequest(true, 90), Token);
        switched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await configuration.NewHoldAsync(Token)).Value.BranchId.ShouldBe(otherBranchId);
    }

    [Fact]
    public async Task Branch_and_principal_kind_are_required_for_ownership_and_scope()
    {
        var (branchId, otherBranchId, accountId) = await ArrangeAsync();
        await using var guestScope = CreateScope();
        var guest = (await guestScope.ServiceProvider.GetRequiredService<WebStoreIdentity>().CreateGuestAsync(Token)).Value;
        await using var accountScope = CreateScope();
        var customer = (await accountScope.ServiceProvider.GetRequiredService<WebStoreIdentity>()
            .ResolveCustomerAsync(accountId, Token)).Value;

        guest.Access.Owns(branchId, null, guest.Access.PrincipalKey).ShouldBeTrue();
        guest.Access.Owns(branchId, (int)guest.Access.PrincipalKey, null).ShouldBeFalse();
        customer.Owns(branchId, accountId, null).ShouldBeTrue();
        customer.Owns(branchId, null, accountId).ShouldBeFalse();
        customer.Owns(otherBranchId, accountId, null).ShouldBeFalse();

        var db = guestScope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.WebStoreSettings.Select(row => row.BranchId).ToArrayAsync(Token)).ShouldBe(new[] { branchId });
        db.WebDeliveryRoutes.Add(new() { BranchId = otherBranchId, CompanyId = 1, GovernorateId = 1, IsActive = true });
        await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(Token));
        Factory.CurrentUser.UserId.ShouldBeNull();

        Factory.Clock.Advance(TimeSpan.FromDays(30));
        await using var later = CreateScope();
        var expired = await later.ServiceProvider.GetRequiredService<WebStoreIdentity>().ResolveGuestAsync(guest.Token, Token);
        expired.Error!.Code.ShouldBe("web_identity_invalid");
    }

    [Fact]
    public async Task Concurrent_replay_runs_once_and_changed_content_is_rejected()
    {
        await ArrangeAsync();
        await using var initialScope = CreateScope();
        var guest = (await initialScope.ServiceProvider.GetRequiredService<WebStoreIdentity>().CreateGuestAsync(Token)).Value;
        var writes = 0;

        async Task<Result<WebRequestResult>> Submit(byte[] payload)
        {
            await using var scope = CreateScope();
            var access = (await scope.ServiceProvider.GetRequiredService<WebStoreIdentity>()
                .ResolveGuestAsync(guest.Token, Token)).Value;
            return await scope.ServiceProvider.GetRequiredService<WebRequestReplay>().ExecuteAsync(access, "submit", "order-1",
                payload, () =>
                {
                    Interlocked.Increment(ref writes);
                    return Task.FromResult(Result<WebRequestResult>.Success(new(12, 201)));
                }, Token);
        }

        var results = await Task.WhenAll(Submit([1]), Submit([1]));
        results.ShouldAllBe(result => result.IsSuccess);
        results[0].Value.ShouldBe(results[1].Value);
        (await Submit([2])).Error!.Code.ShouldBe("web_request_key_reused");
        writes.ShouldBe(1);
    }

    [Fact]
    public async Task Default_route_uses_the_current_shipping_rate_and_stops_when_it_expires()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (branchId, _, _) = await ArrangeAsync();
        Factory.CurrentUser.HasAllBranchAccess = true;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var company = new ShippingCompany { Name = "Web Carrier", NormalizedName = "WEB CARRIER" };
        var governorate = await db.Governorates.OrderBy(row => row.Id).FirstAsync(row => row.IsActive, Token);
        db.ShippingCompanies.Add(company);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        db.ShippingRates.Add(new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m,
            EffectiveFromUtc = now, EffectiveToUtc = now.AddHours(1), CreatedAtUtc = now, CreatedById = owner.Id,
        });
        await db.SaveChangesAsync(Token);

        var configuration = scope.ServiceProvider.GetRequiredService<WebStoreConfiguration>();
        (await configuration.QuoteAsync(governorate.Id, Token)).Error!.Code.ShouldBe("web_route_unavailable");
        (await configuration.SetRouteAsync(branchId, governorate.Id, new(company.Id), Token)).IsSuccess.ShouldBeTrue();
        var quote = (await configuration.QuoteAsync(governorate.Id, Token)).Value;
        quote.BranchId.ShouldBe(branchId);
        quote.CompanyId.ShouldBe(company.Id);
        Factory.Clock.Advance(TimeSpan.FromHours(2));
        (await configuration.QuoteAsync(governorate.Id, Token)).Error!.Code.ShouldBe("shipping_rate_unavailable");
    }

    private async Task UseTokenAsync(HttpClient client, User user)
    {
        await using var scope = CreateScope();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenService.CreateAccessToken(user).Value);
    }

    private async Task<(int Branch, int OtherBranch, int Account)> ArrangeAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Web branch" };
        var other = new Branch { Name = "Other branch" };
        var customer = new Customer { FullName = "Web Customer", SearchName = "WEB CUSTOMER",
            Phone = "01012345678", NormalizedPhone = "01012345678" };
        db.AddRange(branch, other, customer);
        await db.SaveChangesAsync(Token);
        var account = new CustomerAccount { CustomerId = customer.Id, Email = "web@example.test" };
        db.AddRange(account, new WebStoreSettings { BranchId = branch.Id, Enabled = true },
            new WebStoreSettings { BranchId = other.Id });
        await db.SaveChangesAsync(Token);
        return (branch.Id, other.Id, account.Id);
    }
}
