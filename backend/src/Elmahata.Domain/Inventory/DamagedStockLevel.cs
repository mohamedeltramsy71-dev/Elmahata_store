using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>Accepted damaged stock held outside the sellable balance.</summary>
public class DamagedStockLevel : IBranchOwned
{
    public int VariantId { get; init; }

    public ProductVariant Variant { get; init; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public int Quantity { get; set; }

    public decimal CarryingCost { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
