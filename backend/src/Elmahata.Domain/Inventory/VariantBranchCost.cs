using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>The weighted average cost of a variant in a branch.</summary>
public class VariantBranchCost : IBranchOwned
{
    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public decimal AverageCost { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
