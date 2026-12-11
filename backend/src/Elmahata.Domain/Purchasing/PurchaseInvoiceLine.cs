using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;

namespace Elmahata.Domain.Purchasing;

/// <summary>One item line on a purchase invoice.</summary>
public class PurchaseInvoiceLine
{
    public long Id { get; init; }

    public long PurchaseInvoiceId { get; init; }

    public PurchaseInvoice PurchaseInvoice { get; init; } = null!;

    public int VariantId { get; init; }

    public ProductVariant Variant { get; init; } = null!;

    public StockLocation Location { get; init; }

    public int Quantity { get; init; }

    public decimal UnitCost { get; init; }

    public decimal LineTotal { get; init; }

    public int ReturnedQuantity { get; set; }

    public decimal? AppliedSalePrice { get; init; }

    public decimal? AppliedMinSalePrice { get; init; }

    public string? Notes { get; init; }

    public byte[] RowVersion { get; set; } = [];
}
