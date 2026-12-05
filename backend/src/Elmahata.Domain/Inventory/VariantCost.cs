using Elmahata.Domain.Catalog;

namespace Elmahata.Domain.Inventory;

/// <summary>The weighted average cost of a variant across all branches.</summary>
public class VariantCost
{
    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public decimal AverageCost { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
