using Elmahata.Domain.Common;

namespace Elmahata.Domain.ServiceProviders;

public enum ServiceOperationKind : byte
{
    TopUp = 1,
    Reversal,
    CloseDay,
    Correction,
}

public sealed class ServiceCompany : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedById { get; set; }
    public DateTime? DisabledAtUtc { get; set; }
    public int? DisabledById { get; set; }
    public string? DisableReason { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class ServiceMachine : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ProviderId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public decimal InitialBalance { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedById { get; set; }
    public DateOnly? RetiredOn { get; set; }
    public DateTime? RetiredAtUtc { get; set; }
    public int? RetiredById { get; set; }
    public string? RetireReason { get; set; }
    public DateTime LastActivityAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class ServiceOperation : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long MachineId { get; set; }
    public Guid OperationId { get; set; }
    public ServiceOperationKind Kind { get; set; }
    public DateOnly BusinessDate { get; set; }
    public int ActorId { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    public string? Reason { get; set; }
    public string? Reference { get; set; }
    public string ProviderNameSnapshot { get; set; } = string.Empty;
    public string MachineNameSnapshot { get; set; } = string.Empty;
}

public sealed class ServiceTopUp : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long MachineId { get; set; }
    public long OperationRowId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public byte LineNo { get; set; }
    public decimal SignedAmount { get; set; }
    public long? ReversalOfId { get; set; }
}

public sealed class ServiceDayClosureRevision : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long MachineId { get; set; }
    public long OperationRowId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public int Revision { get; set; }
    public long? SupersedesId { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal NetTopUps { get; set; }
    public decimal ClosingBalance { get; set; }
    public decimal ConsumedAmount { get; private set; }
}
