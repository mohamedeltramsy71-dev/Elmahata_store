using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Suppliers;

/// <summary>Current supplier balance for a single branch. Positive = owed to supplier; negative = credit.</summary>
public class SupplierBranchBalance : IBranchOwned
{
    public int SupplierId { get; init; }

    public Supplier Supplier { get; init; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public decimal Balance { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
