using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>One piece that is followed by its IMEI or serial number.</summary>
public class ProductUnit : AuditableEntity, IBranchOwned
{
    public long Id { get; set; }

    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public StockLocation Location { get; set; }

    public string Serial1 { get; set; } = string.Empty;

    /// <summary>The second IMEI of a dual SIM device.</summary>
    public string? Serial2 { get; set; }

    public ProductUnitCondition Condition { get; set; }

    public ProductUnitStatus Status { get; set; }

    public decimal UnitCost { get; set; }

    public string? ConditionNotes { get; set; }

    public long? PurchaseLineId { get; set; }

    public long? SaleLineId { get; set; }

    public DateTime? SoldAtUtc { get; set; }

    public DateTime? WarrantyEndsAtUtc { get; set; }
}
