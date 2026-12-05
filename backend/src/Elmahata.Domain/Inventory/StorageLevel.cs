using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>Stored quantity of a variant in a branch, which cannot be sold.</summary>
public class StorageLevel : IBranchOwned
{
    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public int Quantity { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
