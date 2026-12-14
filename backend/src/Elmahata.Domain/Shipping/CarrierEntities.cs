using Elmahata.Domain.Common;

namespace Elmahata.Domain.Shipping;

public enum CarrierEntryKind : byte { CodCollected = 1, OutboundFee, ReturnFee, Settlement, SettlementReversal }

public sealed class CarrierBranchBalance : IBranchOwned
{
    public int CompanyId { get; set; }
    public int BranchId { get; set; }
    public decimal Balance { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class CarrierEntry : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int CompanyId { get; set; }
    public long ShippingOrderId { get; set; }
    public CarrierEntryKind Kind { get; set; }
    public decimal SignedAmount { get; set; }
    public decimal BalanceAfter { get; set; }
    public long? ShippingEventId { get; set; }
    public long? AllocationId { get; set; }
    public long? ReversalOfId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public int ActorId { get; set; }
    public string? Reason { get; set; }
}

public sealed class CarrierSettlement : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int CompanyId { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateTime PostedAtUtc { get; set; }
    public int PostedById { get; set; }
    public decimal NetAmount { get; set; }
    public Guid ClientSettlementKey { get; set; }
    public long? MoneyTransactionId { get; set; }
    public long? ReversalOfId { get; set; }
    public string? ExternalReference { get; set; }
    public string? Reason { get; set; }
}

public sealed class CarrierSettlementAllocation : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int CompanyId { get; set; }
    public long SettlementId { get; set; }
    public long ShippingOrderId { get; set; }
    public decimal AppliedAmount { get; set; }
    public long? OriginalAllocationId { get; set; }
}
