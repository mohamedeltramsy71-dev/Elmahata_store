using Elmahata.Application.Abstractions;
using Elmahata.Application.Authentication;
using Elmahata.Application.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class CustomerSessions(IAppDbContext db, IClock clock, IRefreshTokenGenerator tokens, SessionSettings settings, ICustomerAccountLock accountLock)
{
    internal RefreshToken Issue(CustomerAccount account, out CustomerSession session)
    {
        var now = clock.UtcNow;
        var access = tokens.Create();
        var refresh = tokens.Create();
        session = new(access, now.AddMinutes(30), refresh, now + settings.RefreshTokenLifetime);
        var row = new RefreshToken
        {
            CustomerAccount = account,
            AccessTokenHash = tokens.Hash(access),
            AccessExpiresAtUtc = session.AccessExpiresAtUtc,
            TokenHash = tokens.Hash(refresh),
            CreatedAtUtc = now,
            ExpiresAtUtc = session.RefreshExpiresAtUtc,
        };
        db.RefreshTokens.Add(row);
        return row;
    }

    public async Task<int?> ResolveAsync(string token, CancellationToken cancellationToken)
    {
        var hash = tokens.Hash(token);
        var now = clock.UtcNow;
        return await db.RefreshTokens.AsNoTracking()
            .Where(row => row.CustomerAccountId != null && row.AccessTokenHash == hash &&
                row.AccessExpiresAtUtc > now && row.ExpiresAtUtc > now && row.RevokedAtUtc == null && row.ReplacedByTokenId == null &&
                row.CustomerAccount!.IsActive && !row.CustomerAccount.IsDeleted &&
                db.Customers.Any(customer => customer.Id == row.CustomerAccount.CustomerId && customer.IsActive))
            .Select(row => row.CustomerAccountId).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Result<CustomerSession>> RefreshAsync(string token, CancellationToken cancellationToken)
    {
        var hash = tokens.Hash(token);
        var accountId = await FindOwnerAsync(hash, cancellationToken);
        if (accountId is not int id)
        {
            return Invalid();
        }

        await using var transaction = await db.BeginConsistentReadAsync(cancellationToken);
        await accountLock.AcquireAsync(id, cancellationToken);
        var row = await FindAsync(hash, id, cancellationToken);
        var now = clock.UtcNow;
        if (row?.CustomerAccount is not { IsActive: true, IsDeleted: false } account ||
            !await db.Customers.AnyAsync(customer => customer.Id == account.CustomerId && customer.IsActive, cancellationToken))
        {
            return Invalid();
        }

        if (row.ReplacedByTokenId is not null)
        {
            await RevokeAllAsync(account.Id, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Invalid();
        }

        if (!row.IsActive(now))
        {
            return Invalid();
        }

        row.Revoke(now);
        var replacement = Issue(account, out var session);
        await db.SaveChangesAsync(cancellationToken);
        row.ReplacedByTokenId = replacement.Id;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<CustomerSession>.Success(session);
    }

    public async Task LogOutAsync(string token, CancellationToken cancellationToken)
    {
        var hash = tokens.Hash(token);
        var accountId = await FindOwnerAsync(hash, cancellationToken);
        if (accountId is not int id)
        {
            return;
        }

        await using var transaction = await db.BeginConsistentReadAsync(cancellationToken);
        await accountLock.AcquireAsync(id, cancellationToken);
        var row = await FindAsync(hash, id, cancellationToken);
        if (row is not null)
        {
            row.Revoke(clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    internal async Task RevokeAllAsync(int accountId, CancellationToken token)
    {
        var now = clock.UtcNow;
        var rows = await db.RefreshTokens.Where(row => row.CustomerAccountId == accountId &&
            row.RevokedAtUtc == null && row.ExpiresAtUtc > now).ToListAsync(token);
        foreach (var row in rows)
        {
            row.Revoke(now);
        }
    }

    private Task<int?> FindOwnerAsync(string hash, CancellationToken cancellationToken) =>
        db.RefreshTokens.AsNoTracking().Where(row => row.CustomerAccountId != null && row.TokenHash == hash)
            .Select(row => row.CustomerAccountId).SingleOrDefaultAsync(cancellationToken);

    private Task<RefreshToken?> FindAsync(string hash, int accountId, CancellationToken cancellationToken) =>
        db.RefreshTokens.Include(row => row.CustomerAccount)
            .SingleOrDefaultAsync(row => row.CustomerAccountId == accountId && row.TokenHash == hash, cancellationToken);

    private static Result<CustomerSession> Invalid() =>
        Result<CustomerSession>.Failure(Error.Unauthorized("جلسة العميل غير صالحة.", "web_customer_session_invalid"));
}
