namespace Elmahata.Domain.Customers;

/// <summary>A single use password reset request. Only the token hash is stored.</summary>
public class CustomerPasswordReset
{
    public long Id { get; set; }

    public int CustomerAccountId { get; set; }

    public CustomerAccount CustomerAccount { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? UsedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
