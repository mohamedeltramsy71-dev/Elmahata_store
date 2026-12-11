using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;

namespace Elmahata.Domain.Purchasing;

/// <summary>One item line on a purchase return.</summary>
public class PurchaseReturnLine
{
    public long Id { get; init; }

    public long PurchaseReturnId { get; init; }

    public PurchaseReturn PurchaseReturn { get; init; } = null!;

    public long PurchaseInvoiceLineId { get; init; }

    public PurchaseInvoiceLine PurchaseInvoiceLine { get; init; } = null!;

    public int VariantId { get; init; }

    public ProductVariant Variant { get; init; } = null!;

    public StockLocation Location { get; init; }

    public int Quantity { get; init; }

    public decimal UnitCost { get; init; }

    public decimal LineTotal { get; init; }

    public ICollection<PurchaseReturnUnit> Units { get; } = [];
}
