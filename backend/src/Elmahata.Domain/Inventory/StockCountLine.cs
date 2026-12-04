using Elmahata.Domain.Catalog;

namespace Elmahata.Domain.Inventory;

/// <summary>A variant of a count. It is frozen while the count is open.</summary>
public class StockCountLine
{
    public long Id { get; set; }

    public int StockCountId { get; set; }

    public StockCount StockCount { get; set; } = null!;

    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    /// <summary>The stock at the moment the count started.</summary>
    public int SystemQuantity { get; set; }

    /// <summary>Null until the variant is counted. Zero is a count.</summary>
    public int? CountedQuantity { get; set; }

    public DateTime? CountedAtUtc { get; set; }

    public int? CountedById { get; set; }

    public string? Reason { get; set; }

    public ICollection<StockCountUnit> Units { get; } = [];
}
