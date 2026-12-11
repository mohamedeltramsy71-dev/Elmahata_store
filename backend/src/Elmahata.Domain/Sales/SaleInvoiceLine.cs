using Elmahata.Domain.Catalog;

namespace Elmahata.Domain.Sales;

/// <summary>A quantity, its historical price and cost, and the policies printed for the sale.</summary>
public class SaleInvoiceLine
{
    public long Id { get; init; }

    public long InvoiceId { get; init; }

    public SaleInvoice Invoice { get; init; } = null!;

    public int LineNo { get; init; }

    public int VariantId { get; init; }

    public ProductVariant Variant { get; init; } = null!;

    public int? CategoryIdAtSale { get; init; }

    public string ProductNameSnapshot { get; init; } = string.Empty;

    public string VariantLabelSnapshot { get; init; } = string.Empty;

    public string? CodeSnapshot { get; init; }

    public int Quantity { get; init; }

    public decimal CatalogUnitPrice { get; init; }

    public decimal ChargedUnitPrice { get; init; }

    public decimal MinimumUnitPriceSnapshot { get; init; }

    public decimal GrossAmount { get; init; }

    public decimal LineDiscount { get; init; }

    public decimal AllocatedInvoiceDiscount { get; init; }

    public decimal NetAmount { get; init; }

    public decimal CostAmount { get; init; }

    public bool CostUnknown { get; init; }

    public bool ReturnAllowed { get; init; }

    public int? ReturnDays { get; init; }

    public int? ExchangeDays { get; init; }

    public int? WarrantyDays { get; init; }

    public string? PolicyNotes { get; init; }

    public string? BelowMinimumReason { get; init; }

    public string? NegativeStockReason { get; init; }

    public ICollection<SaleLineUnit> Units { get; } = [];
}
