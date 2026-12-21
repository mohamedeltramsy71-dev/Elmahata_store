using System.Text;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record NewWebGuest(string Token, DateTime ExpiresAtUtc, WebStoreAccess Access);

public sealed class WebStoreIdentity(IAppDbContext db, WebStoreConfiguration store, WebBranchScope scope,
    IClock clock, IWebGuestTokenGenerator tokens, IFileHasher hasher)
{
    private static readonly Error Unavailable = Error.NotFound("المتجر غير متاح.", "web_store_unavailable");
    private static readonly Error InvalidIdentity = Error.Unauthorized("جلسة المتجر غير صالحة.", "web_identity_invalid");

    public async Task<Result<NewWebGuest>> CreateGuestAsync(CancellationToken token)
    {
        var settings = await store.ActiveAsync(token);
        if (settings is null)
        {
            return Result<NewWebGuest>.Failure(Unavailable);
        }

        if (scope.Access is not null)
        {
            throw new InvalidOperationException("Open a new scope to create a guest session.");
        }

        scope.Bind(settings.BranchId);
        var secret = tokens.Create();
        var session = new WebGuestSession
        {
            BranchId = settings.BranchId,
            SessionHash = Hash(secret),
            ExpiresAtUtc = clock.UtcNow.AddDays(30),
        };
        db.WebGuestSessions.Add(session);
        await db.SaveChangesAsync(token);
        return Result<NewWebGuest>.Success(new(secret, session.ExpiresAtUtc,
            scope.Bind(new WebStoreAccess(session.BranchId, WebPrincipalKind.Guest, session.Id, customerId: null))));
    }

    public async Task<Result<WebStoreAccess>> ResolveGuestAsync(string? secret, CancellationToken token)
    {
        if (secret is not { Length: 64 } || !secret.All(Uri.IsHexDigit))
        {
            return Result<WebStoreAccess>.Failure(InvalidIdentity);
        }

        var settings = await store.ActiveAsync(token);
        if (settings is null)
        {
            return Result<WebStoreAccess>.Failure(Unavailable);
        }

        var sessionId = await FindGuestSessionAsync(settings.BranchId, secret, token);
        return sessionId is long id
            ? Result<WebStoreAccess>.Success(scope.Bind(new WebStoreAccess(
                settings.BranchId, WebPrincipalKind.Guest, id, customerId: null)))
            : Result<WebStoreAccess>.Failure(InvalidIdentity);
    }

    internal async Task<long?> FindGuestSessionAsync(int branch, string? secret, CancellationToken token)
    {
        if (secret is not { Length: 64 } || !secret.All(Uri.IsHexDigit))
        {
            return null;
        }

        var hash = Hash(secret);
        var now = clock.UtcNow;
        return await db.WebGuestSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.BranchId == branch && row.SessionHash == hash &&
                row.RevokedAtUtc == null && row.ExpiresAtUtc > now)
            .Select(row => (long?)row.Id).SingleOrDefaultAsync(token);
    }

    // The caller supplies the account ID from the verified customer authentication scheme.
    public async Task<Result<WebStoreAccess>> ResolveCustomerAsync(int verifiedAccountId, CancellationToken token)
    {
        var settings = await store.ActiveAsync(token);
        if (settings is null)
        {
            return Result<WebStoreAccess>.Failure(Unavailable);
        }

        var customerId = await (from account in db.CustomerAccounts.AsNoTracking()
                                join customer in db.Customers.AsNoTracking() on account.CustomerId equals customer.Id
                                where account.Id == verifiedAccountId && account.IsActive && !account.IsDeleted && customer.IsActive
                                select (int?)customer.Id).SingleOrDefaultAsync(token);
        if (customerId is null)
        {
            return Result<WebStoreAccess>.Failure(InvalidIdentity);
        }

        return Result<WebStoreAccess>.Success(scope.Bind(new WebStoreAccess(
            settings.BranchId, WebPrincipalKind.Customer, verifiedAccountId, customerId)));
    }

    public async Task<Result<int>> BindWorkerAsync(int scheduledBranchId, CancellationToken token)
    {
        // Scheduled work can still belong to a former store branch.
        if (!await db.WebStoreSettings.IgnoreQueryFilters().AnyAsync(row => row.BranchId == scheduledBranchId, token))
        {
            return Result<int>.Failure(Unavailable);
        }

        scope.Bind(scheduledBranchId);
        return Result<int>.Success(scheduledBranchId);
    }

    private string Hash(string value) => hasher.Hash(Encoding.ASCII.GetBytes(value));
}

public interface IWebGuestTokenGenerator
{
    string Create();
}
