using System.Text;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public interface IWebReviewCodeProtection
{
    string CreateCode();
    string Protect(string code);
    bool Matches(string protectedCode, string code);
}

public sealed record WebOrderGrant(string Token, DateTime ExpiresAtUtc);
public sealed record WebGuestTracking(Guid OrderId, WebOrderStatus Status, WebShipmentTracking? Shipment);

public sealed class WebReviewAccess(IAppDbContext db, IShippingRowLocks locks, IClock clock, IWebGuestTokenGenerator tokens,
    IFileHasher hasher, IWebReviewCodeProtection codes, ICustomerProofDelivery delivery)
{
    internal static readonly Error Missing = Error.NotFound("الطلب أو صلاحية الوصول غير متاحين.", "web_review_order_unavailable");

    internal async Task<WebOrder?> AuthorizedAsync(int branch, Guid id, WebStoreAccess? owner, string? secret,
        bool tracking, CancellationToken token)
    {
        var order = await db.WebOrders.AsNoTracking().SingleOrDefaultAsync(row => row.BranchId == branch && row.PublicId == id, token);
        if (order is null || owner?.Owns(branch, order.AccountId, order.GuestSessionId) == true) return order;
        if (!IsSecret(secret)) return null;

        string hash = Hash(secret!);
        var now = clock.UtcNow;
        return await db.WebGuestGrants.AnyAsync(row => row.BranchId == branch && row.OrderId == order.Id &&
            row.TokenHash == hash && row.RevokedAtUtc == null && row.ExpiresAtUtc > now &&
            (!tracking || row.Purpose != WebGrantPurpose.Review), token) ? order : null;
    }

    public async Task<Result<WebGuestTracking>> TrackAsync(int branch, Guid id, string secret, CancellationToken token)
    {
        var order = await AuthorizedAsync(branch, id, null, secret, tracking: true, token);
        if (order is null) return Result<WebGuestTracking>.Failure(Missing);
        var shipment = await (from fulfillment in db.WebFulfillments.AsNoTracking()
                              join parcel in db.ShippingOrders.AsNoTracking() on fulfillment.ShippingOrderId equals parcel.Id
                              where fulfillment.BranchId == branch && parcel.BranchId == branch && fulfillment.OrderId == order.Id
                              select new WebShipmentTracking(parcel.Number, parcel.Status, parcel.TrackingNo,
                                  parcel.DispatchedAtUtc, parcel.DeliveredAtUtc)).SingleOrDefaultAsync(token);
        return Result<WebGuestTracking>.Success(new(id, order.Status, shipment));
    }

    public async Task<Result<WebOrderGrant>> IssueTrackingAsync(WebStoreAccess owner, Guid id, CancellationToken token)
    {
        var order = await AuthorizedAsync(owner.BranchId, id, owner, null, tracking: true, token);
        return order is not { GuestSessionId: not null }
            ? Result<WebOrderGrant>.Failure(Missing)
            : await IssueAsync(order.BranchId, order.Id, WebGrantPurpose.Tracking, token);
    }

    public async Task<Result<WebOrderGrant>> IssueReviewAsync(int branch, long id, CancellationToken token)
    {
        if (!await db.WebOrders.AnyAsync(row => row.BranchId == branch && row.Id == id && row.GuestSessionId != null, token) ||
            !await WebReviews.DeliveredAsync(db, branch, id, token))
            return Result<WebOrderGrant>.Failure(Missing);

        return await IssueAsync(branch, id, WebGrantPurpose.Review, token);
    }

    public async Task RequestCodeAsync(int branch, Guid id, CancellationToken token)
    {
        var orderId = await db.WebOrders.AsNoTracking().Where(order => order.BranchId == branch &&
            order.PublicId == id && order.GuestSessionId != null).Select(order => (long?)order.Id).SingleOrDefaultAsync(token);
        if (orderId is not long order) return;

        string code = codes.CreateCode();
        string? phone;
        await using (var tx = await db.Database.BeginTransactionAsync(token))
        {
            await locks.WebOrdersAsync(branch, [order], token);
            // Repricing releases the current reservation before a replacement is accepted.
            // Recover against the last accepted order, even with no current reservation.
            var snapshot = await db.WebOrderAttempts.AsNoTracking()
                .Where(attempt => attempt.BranchId == branch && attempt.OrderId == order)
                .OrderByDescending(attempt => attempt.AttemptNo)
                .Select(attempt => attempt.Snapshot).FirstOrDefaultAsync(token);
            phone = snapshot is null ? null : JsonSerializer.Deserialize<WebCheckoutDetails>(snapshot)?.Address.Phone;
            if (string.IsNullOrWhiteSpace(phone)) return;
            var now = clock.UtcNow;
            var latest = await LatestAsync(branch, order, token);
            if (latest?.CreatedAtUtc > now.AddMinutes(-2)) return;
            if (latest is not null && latest.ClosedAtUtc is null) latest.ClosedAtUtc = now;
            db.WebPhoneChallenges.Add(new WebPhoneChallenge
            {
                BranchId = branch, OrderId = order, ProtectedCode = codes.Protect(code),
                CreatedAtUtc = now, ExpiresAtUtc = now.AddMinutes(10),
            });
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
        }

        try { await delivery.SendOrderCodeAsync(phone, code, token); }
        catch (CustomerProofUnavailableException) { /* Return the same acknowledgement for every request. */ }
    }

    public async Task<Result<WebOrderGrant>> VerifyCodeAsync(int branch, Guid id, string code, CancellationToken token)
    {
        var order = await db.WebOrders.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == branch && row.PublicId == id && row.GuestSessionId != null, token);
        if (order is null || code.Length != 6 || !code.All(char.IsAsciiDigit)) return Result<WebOrderGrant>.Failure(Missing);

        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.WebOrdersAsync(branch, [order.Id], token);
        var latest = await LatestAsync(branch, order.Id, token);
        var now = clock.UtcNow;
        if (latest is null || latest.ClosedAtUtc != null || latest.ExpiresAtUtc <= now || latest.Attempts >= 5)
            return Result<WebOrderGrant>.Failure(Missing);
        latest.Attempts++;
        bool valid = codes.Matches(latest.ProtectedCode, code);
        if (valid || latest.Attempts == 5) latest.ClosedAtUtc = now;
        var grant = valid ? await ReplaceAsync(branch, order.Id, WebGrantPurpose.VerifiedPhone, now, token) : null;
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return grant is null ? Result<WebOrderGrant>.Failure(Missing) : Result<WebOrderGrant>.Success(grant);
    }

    public async Task<Result> RevokeAsync(int branch, long order, CancellationToken token)
    {
        if (!await db.WebOrders.AnyAsync(row => row.BranchId == branch && row.Id == order && row.GuestSessionId != null, token))
            return Result.Failure(Missing);
        await locks.WebOrdersAsync(branch, [order], token);
        var now = clock.UtcNow;
        var grants = await db.WebGuestGrants.Where(row => row.BranchId == branch && row.OrderId == order &&
            row.RevokedAtUtc == null && row.ExpiresAtUtc > now).ToListAsync(token);
        foreach (var grant in grants) grant.RevokedAtUtc = now;
        var challenges = await db.WebPhoneChallenges.Where(row => row.BranchId == branch && row.OrderId == order &&
            row.ClosedAtUtc == null && row.ExpiresAtUtc > now).ToListAsync(token);
        foreach (var challenge in challenges) challenge.ClosedAtUtc = now;
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private async Task<Result<WebOrderGrant>> IssueAsync(int branch, long order, WebGrantPurpose purpose, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.WebOrdersAsync(branch, [order], token);
        var grant = await ReplaceAsync(branch, order, purpose, clock.UtcNow, token);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return Result<WebOrderGrant>.Success(grant);
    }

    private async Task<WebOrderGrant> ReplaceAsync(int branch, long order, WebGrantPurpose purpose, DateTime now, CancellationToken token)
    {
        var previous = await db.WebGuestGrants.Where(row => row.BranchId == branch && row.OrderId == order &&
            row.Purpose == purpose && row.RevokedAtUtc == null && row.ExpiresAtUtc > now).ToListAsync(token);
        foreach (var row in previous) row.RevokedAtUtc = now;
        string secret = tokens.Create();
        var expires = purpose == WebGrantPurpose.VerifiedPhone ? now.AddHours(1) : now.AddDays(30);
        db.WebGuestGrants.Add(new WebGuestGrant
        {
            BranchId = branch, OrderId = order, Purpose = purpose, ExpiresAtUtc = expires, TokenHash = Hash(secret),
        });
        return new(secret, expires);
    }

    private Task<WebPhoneChallenge?> LatestAsync(int branch, long order, CancellationToken token) =>
        db.WebPhoneChallenges.Where(row => row.BranchId == branch && row.OrderId == order)
            .OrderByDescending(row => row.Id).FirstOrDefaultAsync(token);

    private static bool IsSecret(string? secret) => secret is { Length: 64 } && secret.All(Uri.IsHexDigit);
    private string Hash(string secret) => hasher.Hash(Encoding.ASCII.GetBytes(secret));
}
