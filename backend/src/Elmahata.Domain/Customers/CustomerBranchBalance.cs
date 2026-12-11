using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Customers;

/// <summary>The current customer balance in one branch, backed by the ledger.</summary>
public class CustomerBranchBalance : IBranchOwned
{
    public int CustomerId { get; init; }

    public Customer Customer { get; init; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public decimal Balance { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
