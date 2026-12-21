using Elmahata.Domain.Customers;

namespace Elmahata.Domain.Identity;

/// <summary>
/// A session of either a staff user or a customer account. Only the token hash is stored.
/// </summary>
public class RefreshToken
{
    public long Id { get; set; }

    public int? UserId { get; set; }

    public User? User { get; set; }

    public int? CustomerAccountId { get; set; }

    public CustomerAccount? CustomerAccount { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public string? AccessTokenHash { get; set; }

    public DateTime? AccessExpiresAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public string? CreatedByIp { get; set; }

    public string? DeviceName { get; set; }

    public DateTime? RevokedAtUtc { get; private set; }

    /// <summary>Links rotated tokens, so that reuse of an old one can be detected.</summary>
    public long? ReplacedByTokenId { get; set; }

    public bool IsActive(DateTime nowUtc) => RevokedAtUtc is null && ExpiresAtUtc > nowUtc;

    /// <summary>Revokes the session. The first revocation time is kept.</summary>
    public void Revoke(DateTime nowUtc) => RevokedAtUtc ??= nowUtc;
}
