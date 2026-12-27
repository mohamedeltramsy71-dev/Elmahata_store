using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Seed a real staff session for tests that intentionally bypass password login.</summary>
internal static class StaffTestSession
{
    internal static long Create(IServiceProvider services, User user)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var generator = scope.ServiceProvider.GetRequiredService<IRefreshTokenGenerator>();
        var now = scope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
        var row = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = generator.Hash(generator.Create()),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(14),
        };
        db.RefreshTokens.Add(row);
        db.SaveChanges();
        return row.Id;
    }

    internal static AccessToken Issue(IServiceProvider services, User user) =>
        services.GetRequiredService<ITokenService>().CreateAccessToken(user, Create(services, user));
}
