using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public sealed class WebStoreSettings : IBranchOwned
{
    public int BranchId { get; set; }
    public bool Enabled { get; set; }
    public int HoldMinutes { get; set; } = 1440;
    public string? WhatsAppNumber { get; set; }
    public string? ContactMailbox { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class WebDeliveryRoute : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int GovernorateId { get; set; }
    public int CompanyId { get; set; }
    public bool IsActive { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class WebGuestSession : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public string SessionHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public enum WebPrincipalKind : byte
{
    Customer = 1,
    Guest = 2,
}

public sealed class WebRequestKey : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public WebPrincipalKind PrincipalKind { get; set; }
    public long PrincipalKey { get; set; }
    public string Operation { get; set; } = string.Empty;
    public string ClientKey { get; set; } = string.Empty;
    public string RequestDigest { get; set; } = string.Empty;
    public long? ResourceId { get; set; }
    public int? ResultCode { get; set; }
}
