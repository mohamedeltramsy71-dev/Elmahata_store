using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Numbering;

namespace Elmahata.Domain.Suppliers;

/// <summary>One line of the branch-scoped supplier ledger. Lines are append-only.</summary>
public class SupplierEntry : IBranchOwned, IAppendOnly
{
    public long Id { get; init; }

    public int SupplierId { get; init; }

    public Supplier Supplier { get; init; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public SupplierEntryType Type { get; init; }

    /// <summary>Positive increases what is owed to the supplier; negative decreases it; never zero.</summary>
    public decimal Amount { get; init; }

    public decimal BalanceAfter { get; init; }

    public DocumentType? SourceType { get; init; }

    public long? SourceId { get; init; }

    public long? ReversalOfEntryId { get; init; }

    public SupplierEntry? ReversalOfEntry { get; init; }

    public string? Reason { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public int? CreatedById { get; init; }

    public User? CreatedBy { get; init; }
}
