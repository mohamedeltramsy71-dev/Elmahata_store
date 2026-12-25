using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public sealed class WebRefundPayment : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long DueId { get; set; }
    public Guid PaymentKey { get; set; }
    public decimal Amount { get; set; }
    public long AccountId { get; set; }
    public long? ShiftId { get; set; }
    public long MoneyTransactionId { get; set; }
    public DateTime PostedAtUtc { get; set; }
    public int ActorId { get; set; }
    public string Reference { get; set; } = string.Empty;
}

public sealed class WebRefusalBalance : IBranchOwned
{
    public int BranchId { get; set; }
    public long ShipmentReturnId { get; set; }
    public long OrderId { get; set; }
    public long ClosureEventId { get; set; }
    public decimal ChargeAmount { get; set; }
    public decimal AppliedFromPrepayment { get; set; }
    public long? ResolutionEventId { get; set; }
    public long? LateReceiptDueId { get; set; }
    public decimal AppliedFromLateReceipt { get; set; }
}
