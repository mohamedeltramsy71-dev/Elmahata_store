namespace Elmahata.Domain.Customers;

public sealed class CustomerSignup
{
    public long Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string EmailProofHash { get; set; } = string.Empty;
    public string PhoneProofHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? UsedAtUtc { get; set; }
}

public sealed class WebAddress
{
    public long Id { get; set; }
    public int AccountId { get; set; }
    public string Label { get; set; } = string.Empty;
    public string RecipientName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string WhatsApp { get; set; } = string.Empty;
    public int GovernorateId { get; set; }
    public string City { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public bool IsDefault { get; set; }
    public DateTime? DisabledAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
