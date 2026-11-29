using Elmahata.Domain.Identity;

namespace Elmahata.Domain.Idempotency;

/// <summary>Remembers a processed request, so that retrying it does not repeat the operation.</summary>
public class IdempotencyKey
{
    public long Id { get; set; }

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public string Key { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public int? StatusCode { get; set; }

    public string? ResponseBody { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }
}
