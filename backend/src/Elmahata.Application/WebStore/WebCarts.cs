using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Sales;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebCarts(IAppDbContext db, IClock clock, WebBranchScope scope, WebStoreIdentity identity,
    WebCatalogListings catalog, CashierStockReader stock, WebCartPricing pricing, WebCatalogDiscovery discovery)
{
    private const int MaxLines = 100;
    private const int MaxQuantity = 1_000_000;
    private static readonly Error Unavailable = Error.Conflict("الصنف أو الكمية غير متاحة.", "web_cart_item_unavailable");
    private static readonly Error Changed = Error.Conflict("السلة اتغيرت. راجعها وأكد الدمج مرة تانية.", "web_cart_changed");
    private static readonly Error CartLimit = Error.Validation("السلة تجاوزت الحد المسموح.", "web_cart_limit");
    private static readonly Error GuestMissing = Error.NotFound("سلة الزائر غير متاحة.", "web_guest_cart_missing");

    public async Task<WebCartDetails> ReadAsync(WebStoreAccess owner, CancellationToken token)
    {
        EnsureAccess(owner);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var cart = await Owned(owner).AsNoTracking().SingleOrDefaultAsync(token);
        var result = await DescribeAsync(owner.BranchId, cart, token);
        await transaction.CommitAsync(token);
        return result;
    }

    public async Task<Result<WebCartDetails>> SetAsync(WebStoreAccess owner, long listingVariantId, int quantity, CancellationToken token)
    {
        EnsureAccess(owner);
        if (listingVariantId <= 0 || quantity is < 1 or > MaxQuantity)
        {
            return Result<WebCartDetails>.Failure(CartLimit);
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var cart = await Owned(owner).SingleOrDefaultAsync(token) ?? NewCart(owner);
        var line = cart.Items.SingleOrDefault(row => row.ListingVariantId == listingVariantId && !row.IsExtra);
        if (line is null && cart.Items.Count >= MaxLines)
        {
            return Result<WebCartDetails>.Failure(CartLimit);
        }

        var options = await OptionsAsync(owner.BranchId, [listingVariantId], token);
        var available = await AvailableAsync(owner.BranchId, options.Values, token);
        var extra = cart.Items.Count(row => row.ListingVariantId == listingVariantId && row.IsExtra);
        if (!options.TryGetValue(listingVariantId, out var option) || available.GetValueOrDefault(option.VariantId) < quantity + extra)
        {
            return Result<WebCartDetails>.Failure(Unavailable);
        }

        if (line is null)
        {
            cart.Items.Add(NewLine(cart.BranchId, listingVariantId, quantity, extra: false));
        }
        else
        {
            line.Quantity = quantity;
        }

        await SaveAsync(cart, token);
        var result = await DescribeAsync(owner.BranchId, cart, token);
        await transaction.CommitAsync(token);
        return Result<WebCartDetails>.Success(result);
    }

    public async Task RemoveAsync(WebStoreAccess owner, long listingVariantId, CancellationToken token)
    {
        EnsureAccess(owner);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var cart = await Owned(owner).SingleOrDefaultAsync(token);
        var line = cart?.Items.SingleOrDefault(row => row.ListingVariantId == listingVariantId && !row.IsExtra);
        if (line is not null)
        {
            db.WebCartItems.Remove(line);
            await SaveAsync(cart!, token);
        }

        await transaction.CommitAsync(token);
    }

    public async Task<Result<WebCatalogSuggestions>> SuggestionsAsync(WebStoreAccess owner, CancellationToken token)
    {
        var cart = await ReadAsync(owner, token);
        var listings = cart.Items.Where(row => row.ListingId.HasValue)
            .Select(row => row.ListingId!.Value).Distinct().ToArray();
        if (listings.Length == 0)
        {
            return Result<WebCatalogSuggestions>.Success(new([], []));
        }

        return await discovery.SuggestionsAsync(owner.BranchId,
            new WebSuggestionQuery { ListingId = listings[0], ExcludeListingIds = listings }, token);
    }

    public async Task<Result<WebCartMergePreview>> PreviewMergeAsync(WebStoreAccess owner, string? guestSecret, CancellationToken token)
    {
        EnsureAccount(owner);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var guestId = await identity.FindGuestSessionAsync(owner.BranchId, guestSecret, token);
        var guest = guestId is long id ? await Active(owner.BranchId).AsNoTracking()
            .SingleOrDefaultAsync(row => row.GuestSessionId == id, token) : null;
        if (guest is null || guest.Items.Count == 0)
        {
            return Result<WebCartMergePreview>.Failure(GuestMissing);
        }

        var account = await Owned(owner).AsNoTracking().SingleOrDefaultAsync(token);
        var guestDetails = await DescribeAsync(owner.BranchId, guest, token);
        var accountDetails = await DescribeAsync(owner.BranchId, account, token);
        await transaction.CommitAsync(token);
        return Result<WebCartMergePreview>.Success(new(guestDetails, accountDetails));
    }

    public async Task<Result<WebCartDetails>> MergeAsync(WebStoreAccess owner, string? guestSecret,
        WebCartMergeRequest request, CancellationToken token)
    {
        EnsureAccount(owner);
        if (!request.Confirm || request.GuestVersion is not { Length: 8 } ||
            request.AccountVersion is { Length: not 8 })
        {
            return Result<WebCartDetails>.Failure(Error.Validation("أكد الدمج بعد مراجعة السلتين.", "web_cart_merge_confirmation"));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        if (await identity.FindGuestSessionAsync(owner.BranchId, guestSecret, token) is not long guestId)
        {
            return Result<WebCartDetails>.Failure(GuestMissing);
        }

        var guest = await Active(owner.BranchId).SingleOrDefaultAsync(row => row.GuestSessionId == guestId, token);
        var account = await Owned(owner).SingleOrDefaultAsync(token);
        if (guest is null)
        {
            // A retry can recover the result only through the same account cart.
            if (account is null || !await db.WebCarts.AnyAsync(row => row.BranchId == owner.BranchId &&
                row.GuestSessionId == guestId && row.Status == WebCartStatus.Merged && row.MergedIntoCartId == account.Id, token))
            {
                return Result<WebCartDetails>.Failure(GuestMissing);
            }

            var replay = await DescribeAsync(owner.BranchId, account, token);
            await transaction.CommitAsync(token);
            return Result<WebCartDetails>.Success(replay);
        }

        if (guest.Items.Count == 0 || !Matches(guest.RowVersion, request.GuestVersion) ||
            !Matches(account?.RowVersion, request.AccountVersion))
        {
            return Result<WebCartDetails>.Failure(Changed);
        }

        account ??= NewCart(owner);
        var merged = account.Items.Concat(guest.Items).GroupBy(row => (row.ListingVariantId, row.IsExtra))
            .ToDictionary(group => group.Key, group => group.Sum(row => (long)row.Quantity));
        if (merged.Count > MaxLines || merged.Values.Any(quantity => quantity > MaxQuantity) ||
            merged.Count(line => line.Key.IsExtra) > 1 || merged.Any(line => line.Key.IsExtra && line.Value != 1))
        {
            return Result<WebCartDetails>.Failure(CartLimit);
        }

        var totals = merged.GroupBy(row => row.Key.ListingVariantId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Value));
        var options = await OptionsAsync(owner.BranchId, totals.Keys.ToArray(), token);
        var available = await AvailableAsync(owner.BranchId, options.Values, token);
        if (totals.Any(row => !options.TryGetValue(row.Key, out var option) ||
            available.GetValueOrDefault(option.VariantId) < row.Value))
        {
            return Result<WebCartDetails>.Failure(Unavailable);
        }

        var existing = account.Items.ToDictionary(row => (row.ListingVariantId, row.IsExtra));
        foreach (var (key, quantity) in merged)
        {
            if (existing.TryGetValue(key, out var line))
            {
                line.Quantity = (int)quantity;
            }
            else
            {
                account.Items.Add(NewLine(owner.BranchId, key.ListingVariantId, (int)quantity, key.IsExtra));
            }
        }

        await SaveAsync(account, token);
        guest.Status = WebCartStatus.Merged;
        guest.MergedIntoCartId = account.Id;
        await SaveAsync(guest, token);
        var result = await DescribeAsync(owner.BranchId, account, token);
        await transaction.CommitAsync(token);
        return Result<WebCartDetails>.Success(result);
    }

    private IQueryable<WebCart> Active(int branch) =>
        db.WebCarts.Where(row => row.BranchId == branch && row.Status == WebCartStatus.Active).Include(row => row.Items);

    internal IQueryable<WebCart> Owned(WebStoreAccess owner) => owner.PrincipalKind == WebPrincipalKind.Customer
        ? Active(owner.BranchId).Where(row => row.AccountId == (int)owner.PrincipalKey)
        : Active(owner.BranchId).Where(row => row.GuestSessionId == owner.PrincipalKey);

    private static WebCart NewCart(WebStoreAccess owner) => new()
    {
        BranchId = owner.BranchId,
        AccountId = owner.PrincipalKind == WebPrincipalKind.Customer ? (int)owner.PrincipalKey : null,
        GuestSessionId = owner.PrincipalKind == WebPrincipalKind.Guest ? owner.PrincipalKey : null,
    };

    private static WebCartItem NewLine(int branch, long option, int quantity, bool extra) =>
        new() { BranchId = branch, ListingVariantId = option, Quantity = quantity, IsExtra = extra };

    private async Task SaveAsync(WebCart cart, CancellationToken token)
    {
        var now = clock.UtcNow;
        cart.UpdatedAtUtc = now > cart.UpdatedAtUtc ? now : cart.UpdatedAtUtc.AddTicks(1);
        if (cart.Id == 0)
        {
            db.WebCarts.Add(cart);
        }

        await db.SaveChangesAsync(token);
    }

    private async Task<WebCartDetails> DescribeAsync(int branch, WebCart? cart, CancellationToken token)
    {
        if (cart is null)
        {
            return new(null, null, []);
        }

        var totals = cart.Items.GroupBy(row => row.ListingVariantId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Quantity));
        var options = await OptionsAsync(branch, totals.Keys.ToArray(), token);
        var available = await AvailableAsync(branch, options.Values, token);
        var prices = await pricing.CatalogPricesAsync(branch, options.Values.Select(row => row.VariantId).Distinct().ToArray(), token);
        var lines = cart.Items.OrderBy(row => row.Id).Select(row =>
        {
            var option = options.GetValueOrDefault(row.ListingVariantId);
            var price = option is null ? null : prices.GetValueOrDefault(option.VariantId)?.UnitPrice;
            return new WebCartLineDetails(row.ListingVariantId, option?.ListingId, option?.Title, option?.Name,
                row.Quantity, row.IsExtra, option is not null && price.HasValue &&
                available.GetValueOrDefault(option.VariantId) >= totals[row.ListingVariantId], price);
        }).ToArray();
        return new(cart.Id, cart.RowVersion, lines);
    }

    internal Task<Dictionary<long, Option>> OptionsAsync(int branch, long[] ids, CancellationToken token)
    {
        var options = from row in db.WebListingVariants.AsNoTracking()
                      join listing in catalog.PublishedListings(branch) on row.ListingId equals listing.Id
                      join variant in catalog.Eligible(branch) on row.VariantId equals variant.Id
                      where row.BranchId == branch && row.IsVisible && ids.Contains(row.Id)
                      select new Option(row.Id, listing.Id, listing.Title, variant.Id, variant.DisplayName,
                          variant.Product.IsSerialTracked);
        return ids.Length == 0 ? Task.FromResult(new Dictionary<long, Option>()) : options.ToDictionaryAsync(row => row.Id, token);
    }

    internal Task<Dictionary<int, int>> AvailableAsync(int branch, IEnumerable<Option> options, CancellationToken token) =>
        stock.AvailableAsync(branch, options.DistinctBy(row => row.VariantId)
            .ToDictionary(row => row.VariantId, row => row.SerialTracked), token);

    internal void EnsureAccess(WebStoreAccess owner)
    {
        if (!ReferenceEquals(scope.Access, owner))
        {
            throw new InvalidOperationException("The cart owner must be resolved in the current store scope.");
        }
    }

    private void EnsureAccount(WebStoreAccess owner)
    {
        EnsureAccess(owner);
        if (owner.PrincipalKind != WebPrincipalKind.Customer)
        {
            throw new InvalidOperationException("Cart merging requires a customer account.");
        }
    }

    private static bool Matches(byte[]? current, byte[]? expected) => current is null
        ? expected is null
        : expected is not null && current.AsSpan().SequenceEqual(expected);

    internal sealed record Option(long Id, long ListingId, string Title, int VariantId, string Name, bool SerialTracked);
}
