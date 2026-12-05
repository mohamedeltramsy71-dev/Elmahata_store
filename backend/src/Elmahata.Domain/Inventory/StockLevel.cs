using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>Sellable goods of a variant in a branch.</summary>
public class StockLevel : IBranchOwned
{
    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    /// <summary>Negative only after the owner sells more than there is.</summary>
    public int Quantity { get; set; }

    /// <summary>Held for pending website orders.</summary>
    public int ReservedQuantity { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
