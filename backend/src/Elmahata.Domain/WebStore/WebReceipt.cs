using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public sealed class WebReceipt : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public long ProofId { get; set; }
    public long WalletAccountId { get; set; }
    public string NormalizedReference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public long MoneyTransactionId { get; set; }
    public int VerifiedById { get; set; }
    public DateTime PostedAtUtc { get; set; }
}

public enum WebRefundDueReason : byte
{
    ExcessReceipt = 1,
    LateReceipt = 2,
    OrderClosed = 3,
    PriceReduced = 4,
    DeliveredReturn = 5,
}

public sealed class WebRefundDue : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public long SourceEventId { get; set; }
    public long? CorrectionId { get; set; }
    public WebRefundDueReason ReasonKind { get; set; }
    public decimal DueAmount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
