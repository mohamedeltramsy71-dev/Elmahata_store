using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public enum WebPaymentProofStatus : byte
{
    Pending = 1,
    Rejected = 2,
    Approved = 3,
}

public sealed class WebPaymentProof : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public long MediaId { get; set; }
    public long DestinationWalletId { get; set; }
    public decimal DeclaredAmount { get; set; }
    public string TransferReference { get; set; } = string.Empty;
    public string NormalizedReference { get; set; } = string.Empty;
    public DateTime SubmittedAtUtc { get; set; }
    public WebPaymentProofStatus Status { get; set; }
    public int? ReviewedById { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? DecisionReason { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class WebPaymentProofEvent : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ProofId { get; set; }
    public WebPaymentProofStatus Status { get; set; }
    public int? StaffId { get; set; }
    public string? Reason { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}
