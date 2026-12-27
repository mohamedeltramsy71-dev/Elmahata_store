using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public enum WebOrderStatus : byte
{
    PendingReview = 1,
    AwaitingApproval = 2,
    Rejected = 3,
    Cancelled = 4,
    Expired = 5,
    Fulfilled = 6,
}

public sealed class WebOrder : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public Guid PublicId { get; set; }
    public string Number { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public int? AccountId { get; set; }
    public long? GuestSessionId { get; set; }
    public WebPrincipalKind SubmitPrincipalKind { get; set; }
    public long SubmitPrincipalKey { get; set; }
    public string SubmitKey { get; set; } = string.Empty;
    public Guid SubmittedQuoteId { get; set; }
    public Guid? PendingQuoteId { get; set; }
    public WebOrderStatus Status { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public int HoldMinutesSnapshot { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public ICollection<WebOrderAttempt> Attempts { get; } = [];
    public ICollection<WebOrderEvent> Events { get; } = [];
}

public sealed class WebOrderAttempt : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public int AttemptNo { get; set; }
    public bool IsCurrent { get; set; }
    public Guid WebOrderKey { get; set; }
    public long PriceDocumentId { get; set; }
    public Guid AcceptedQuoteId { get; set; }
    public DateTime AcceptedAtUtc { get; set; }
    public string QuoteFingerprint { get; set; } = string.Empty;
    public int CompanyId { get; set; }
    public int GovernorateId { get; set; }
    public long RateId { get; set; }
    public string Snapshot { get; set; } = string.Empty;
    public ICollection<WebOrderLineSnapshot> Lines { get; } = [];
}

public sealed class WebOrderLineSnapshot : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long AttemptId { get; set; }
    public long PriceLineId { get; set; }
    public long ListingVariantId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string VariantLabel { get; set; } = string.Empty;
    public string? Sku { get; set; }
    public string PolicySnapshot { get; set; } = string.Empty;
}

public enum WebOrderActorKind : byte
{
    Customer = 1,
    Guest = 2,
    Staff = 3,
    Worker = 4,
}

public sealed class WebOrderEvent : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public WebOrderStatus? FromStatus { get; set; }
    public WebOrderStatus ToStatus { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public WebOrderActorKind ActorKind { get; set; }
    public int? StaffId { get; set; }
    public long? AttemptId { get; set; }
    public string? Reason { get; set; }
    public int? AccountId { get; set; }
}
