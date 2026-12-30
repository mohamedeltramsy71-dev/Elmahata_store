using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    private const string CartRoute = "/api/v1/store/cart";
    private const string FavoritesRoute = "/api/v1/store/me/favorites";

    [Fact]
    public async Task Cart_merge_requires_current_confirmation_and_preserves_both_carts_on_conflict()
    {
        await SeedAsync();
        var (listing, variant, stockVariant) = await ArrangeCartListingAsync();
        var first = await CreateCartCustomerAsync("first", "+201012345678");
        var second = await CreateCartCustomerAsync("second", "+201123456789");
        var item = CartRoute + $"/items/{variant}";

        using var guest = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var opened = await guest.GetAsync(CartRoute, Token);
        opened.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cookie = opened.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("elmahata_store_guest="));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("path=/api/v1/store", Case.Insensitive);
        cookie.ShouldNotContain("domain=", Case.Insensitive);
        guest.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        using var missingHeader = await guest.PutAsJsonAsync(item, new { quantity = 1 }, Token);
        missingHeader.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        guest.DefaultRequestHeaders.Add("X-Client-Type", "web");

        using var added = await guest.PutAsJsonAsync(item, new { quantity = 1 }, Token);
        added.StatusCode.ShouldBe(HttpStatusCode.OK);
        var guestCart = (await added.Content.ReadFromJsonAsync<WebCartDetails>(Token))!;
        // A syntactically supplied but invalid customer credential cannot fall back
        // to the existing guest identity or modify that cart.
        guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-customer-session");
        using var confused = await guest.PutAsJsonAsync(item, new { quantity = 2 }, Token);
        confused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        guest.DefaultRequestHeaders.Authorization = null;
        (await guest.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.Single().Quantity.ShouldBe(1);
        guestCart.Items.Single().ListingId.ShouldBe(listing);
        guestCart.Items.Single().Available.ShouldBeTrue();

        using var anotherGuest = Factory.CreateClient();
        (await anotherGuest.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.ShouldBeEmpty();
        using var noAccount = await guest.GetAsync(FavoritesRoute, Token);
        noAccount.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var customer = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        customer.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        customer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
        using var invalid = await customer.GetAsync(CartRoute, Token);
        invalid.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        customer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first);
        (await customer.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.ShouldBeEmpty();

        var preview = (await customer.GetFromJsonAsync<WebCartMergePreview>(CartRoute + "/merge", Token))!;
        preview.Guest.Version.ShouldBe(guestCart.Version);
        preview.Account.Id.ShouldBeNull();
        using var refused = await customer.PostAsJsonAsync(CartRoute + "/merge",
            new { confirm = false, guestVersion = preview.Guest.Version, accountVersion = preview.Account.Version }, Token);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var accountAdded = await customer.PutAsJsonAsync(item, new { quantity = 1 }, Token);
        accountAdded.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var stale = await ConfirmMergeAsync(customer, preview);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        preview = (await customer.GetFromJsonAsync<WebCartMergePreview>(CartRoute + "/merge", Token))!;
        using var unavailable = await ConfirmMergeAsync(customer, preview);
        unavailable.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await guest.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.Single().Quantity.ShouldBe(1);
        (await customer.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.Single().Quantity.ShouldBe(1);

        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var level = await db.StockLevels.IgnoreQueryFilters().SingleAsync(row => row.VariantId == stockVariant, Token);
            level.ReservedQuantity.ShouldBe(1);
            level.Quantity = 3;
            await db.SaveChangesAsync(Token);
        }

        using var merged = await ConfirmMergeAsync(customer, preview);
        merged.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await merged.Content.ReadFromJsonAsync<WebCartDetails>(Token))!.Items.Single().Quantity.ShouldBe(2);
        using var replay = await ConfirmMergeAsync(customer, preview);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await replay.Content.ReadFromJsonAsync<WebCartDetails>(Token))!.Items.Single().Quantity.ShouldBe(2);
        (await guest.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.ShouldBeEmpty();

        customer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second);
        using var forbiddenReplay = await ConfirmMergeAsync(customer, preview);
        forbiddenReplay.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await customer.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.ShouldBeEmpty();

        customer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first);
        using var removed = await customer.DeleteAsync(item, Token);
        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await customer.GetFromJsonAsync<WebCartDetails>(CartRoute, Token))!.Items.ShouldBeEmpty();
        await using var verification = CreateScope();
        var observed = verification.ServiceProvider.GetRequiredService<AppDbContext>();
        var remaining = await observed.StockLevels.IgnoreQueryFilters().SingleAsync(row => row.VariantId == stockVariant, Token);
        remaining.Quantity.ShouldBe(3);
        remaining.ReservedQuantity.ShouldBe(1);
        (await observed.WebCarts.IgnoreQueryFilters().CountAsync(row => row.Status == WebCartStatus.Merged, Token)).ShouldBe(1);
    }

    [Fact]
    public async Task Favorites_are_account_owned_and_recheck_publication()
    {
        await SeedAsync();
        var (listing, _, _) = await ArrangeCartListingAsync();
        var first = await CreateCartCustomerAsync("first", "+201012345678");
        var second = await CreateCartCustomerAsync("second", "+201123456789");
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first);
        using var added = await client.PostAsJsonAsync(FavoritesRoute, new { listingId = listing }, Token);
        added.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var duplicate = await client.PostAsJsonAsync(FavoritesRoute, new { listingId = listing }, Token);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<WebFavoriteDetails[]>(FavoritesRoute, Token))!.Single().ListingId.ShouldBe(listing);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second);
        using var removedByOther = await client.DeleteAsync(FavoritesRoute + $"/{listing}", Token);
        removedByOther.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<WebFavoriteDetails[]>(FavoritesRoute, Token)).ShouldBeEmpty();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first);
        (await client.GetFromJsonAsync<WebFavoriteDetails[]>(FavoritesRoute, Token))!.Single().ListingId.ShouldBe(listing);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hidden = await db.WebListings.IgnoreQueryFilters().SingleAsync(row => row.Id == listing, Token);
        hidden.HiddenAtUtc = Factory.Clock.UtcNow;
        await db.SaveChangesAsync(Token);
        (await client.GetFromJsonAsync<WebFavoriteDetails[]>(FavoritesRoute, Token)).ShouldBeEmpty();
        using var hiddenAdd = await client.PostAsJsonAsync(FavoritesRoute, new { listingId = listing }, Token);
        hiddenAdd.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var remove = await client.DeleteAsync(FavoritesRoute + $"/{listing}", Token);
        remove.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await db.WebFavorites.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
    }

    [Fact]
    public async Task Favorites_pages_use_timestamp_and_id_with_account_and_branch_scope()
    {
        await SeedAsync();
        var (first, _, _) = await ArrangeCartListingAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var store = await db.WebStoreSettings.IgnoreQueryFilters().AsNoTracking().SingleAsync(Token);
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, await ReadyOwnerAsync());
        var category = await CreateCategoryAsync(admin, "favorite-phones");
        long second = await PublishFavoriteAsync("favorite-second");
        long older = await PublishFavoriteAsync("favorite-older");

        const string pageRoute = FavoritesRoute + "/page";
        using var guest = Factory.CreateClient();
        using var anonymous = await guest.GetAsync(pageRoute, Token);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await CreateCartCustomerAsync("favorite-owner", "+201012345678"));
        foreach (long id in new[] { first, second, older })
        {
            using var added = await client.PostAsJsonAsync(FavoritesRoute, new { listingId = id }, Token);
            added.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        DateTime sameTimestamp = Factory.Clock.UtcNow;
        (await db.WebFavorites.IgnoreQueryFilters().Where(row => row.ListingId == first || row.ListingId == second)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CreatedAtUtc, sameTimestamp), Token)).ShouldBe(2);
        DateTime olderTimestamp = sameTimestamp.AddDays(-1);
        (await db.WebFavorites.IgnoreQueryFilters().Where(row => row.ListingId == older)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CreatedAtUtc, olderTimestamp), Token)).ShouldBe(1);

        using var invalidSize = await client.GetAsync(pageRoute + "?pageSize=101", Token);
        invalidSize.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var halfCursor = await client.GetAsync(pageRoute + "?beforeId=1", Token);
        halfCursor.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var firstResponse = await client.GetAsync(pageRoute + "?pageSize=1", Token);
        firstResponse.EnsureSuccessStatusCode();
        firstResponse.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var firstPage = (await firstResponse.Content.ReadFromJsonAsync<WebFavoritePage>(Token)).ShouldNotBeNull();
        firstPage.Items.ShouldHaveSingleItem().ListingId.ShouldBe(second);
        string nextPage = Continue(firstPage.Next.ShouldNotBeNull());
        var secondPage = (await client.GetFromJsonAsync<WebFavoritePage>(nextPage, Token)).ShouldNotBeNull();
        secondPage.Items.ShouldHaveSingleItem().ListingId.ShouldBe(first);
        secondPage.Items[0].CreatedAtUtc.ShouldBe(firstPage.Items[0].CreatedAtUtc);
        var lastPage = (await client.GetFromJsonAsync<WebFavoritePage>(Continue(secondPage.Next.ShouldNotBeNull()), Token)).ShouldNotBeNull();
        lastPage.Items.ShouldHaveSingleItem().ListingId.ShouldBe(older);
        lastPage.Next.ShouldBeNull();
        (await client.GetFromJsonAsync<WebFavoriteDetails[]>(FavoritesRoute, Token)).ShouldNotBeNull()
            .Select(item => item.ListingId).ShouldBe(new[] { second, first, older });

        using var other = Factory.CreateClient();
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await CreateCartCustomerAsync("favorite-other", "+201123456789"));
        using var otherFavorite = await other.PostAsJsonAsync(FavoritesRoute, new { listingId = second }, Token);
        otherFavorite.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var otherPage = (await other.GetFromJsonAsync<WebFavoritePage>(pageRoute, Token)).ShouldNotBeNull();
        otherPage.Items.ShouldHaveSingleItem().ListingId.ShouldBe(second);
        otherPage.Next.ShouldBeNull();
        (await other.GetFromJsonAsync<WebFavoritePage>(nextPage, Token)).ShouldNotBeNull().Items.ShouldBeEmpty();

        using var deleted = await client.DeleteAsync(FavoritesRoute + $"/{second}", Token);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var listing = await db.WebListings.IgnoreQueryFilters().SingleAsync(row => row.Id == first, Token);
        listing.HiddenAtUtc = Factory.Clock.UtcNow;
        await db.SaveChangesAsync(Token);
        var afterChanges = (await client.GetFromJsonAsync<WebFavoritePage>(nextPage, Token)).ShouldNotBeNull();
        afterChanges.Items.ShouldHaveSingleItem().ListingId.ShouldBe(older);
        afterChanges.Next.ShouldBeNull();

        int otherBranch = await AddBranchAsync();
        using var switched = await admin.PutAsJsonAsync($"/api/v1/web-admin/settings/branches/{otherBranch}",
            new WebSettingsRequest(true, store.HoldMinutes), Token);
        switched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<WebFavoritePage>(pageRoute, Token)).ShouldNotBeNull().Items.ShouldBeEmpty();
        (await client.GetFromJsonAsync<WebFavoritePage>(nextPage, Token)).ShouldNotBeNull().Items.ShouldBeEmpty();

        async Task<long> PublishFavoriteAsync(string slug)
        {
            var variant = await PurchaseJourneyItemAsync(admin, db, store.BranchId, slug, slug);
            var published = await CreatePublishedAsync(admin, new WebListingRequest
            {
                ProductId = variant.ProductId, CategoryId = category.Id, Slug = slug,
                Title = slug, VariantIds = [variant.Id],
            });
            return published.Id;
        }

        static string Continue(WebFavoriteCursor cursor) =>
            pageRoute + $"?pageSize=1&beforeId={cursor.Id}&beforeCreatedAtUtc=" +
            Uri.EscapeDataString(cursor.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
    }

    private async Task<(long Listing, long Option, int Variant)> ArrangeCartListingAsync()
    {
        var owner = await ReadyOwnerAsync();
        var (product, variant, _, _) = await ArrangeProductAsync();
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var category = await CreateCategoryAsync(admin, "cart-phones");
        var listing = await CreatePublishedAsync(admin, new WebListingRequest
        {
            ProductId = product, CategoryId = category.Id, Slug = "cart-phone", Title = "Cart phone", VariantIds = [variant],
        });
        return (listing.Id, listing.Variants.Single().ListingVariantId, variant);
    }

    private async Task<string> CreateCartCustomerAsync(string name, string phone)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenGenerator>();
        var customer = new Customer { FullName = name, SearchName = name.ToUpperInvariant(), Phone = phone, NormalizedPhone = phone };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(Token);

        var access = tokens.Create();
        var now = Factory.Clock.UtcNow;
        db.RefreshTokens.Add(new RefreshToken
        {
            CustomerAccount = new CustomerAccount { CustomerId = customer.Id, Email = name + "@example.test" },
            TokenHash = tokens.Hash(tokens.Create()), AccessTokenHash = tokens.Hash(access),
            CreatedAtUtc = now, ExpiresAtUtc = now.AddHours(2), AccessExpiresAtUtc = now.AddHours(1),
        });
        await db.SaveChangesAsync(Token);
        return access;
    }

    private static Task<HttpResponseMessage> ConfirmMergeAsync(HttpClient client, WebCartMergePreview preview) =>
        client.PostAsJsonAsync(CartRoute + "/merge",
            new { confirm = true, guestVersion = preview.Guest.Version, accountVersion = preview.Account.Version }, Token);
}
