namespace Elmahata.Domain.Sales;

/// <summary>A return against an original sale line with its actual disposition.</summary>
public class SaleReturnLine
{
    public long Id { get; init; }

    public long ReturnId { get; init; }

    public long OriginalInvoiceId { get; init; }

    public SaleReturn Return { get; init; } = null!;

    public long OriginalSaleLineId { get; init; }

    public SaleInvoiceLine OriginalSaleLine { get; init; } = null!;

    public int Quantity { get; init; }

    public decimal NetRefund { get; init; }

    public decimal ReversedCost { get; init; }

    public bool CostUnknown { get; init; }

    public SaleReturnDisposition Disposition { get; init; }

    public string Reason { get; init; } = string.Empty;

    public string? ConditionNotes { get; init; }

    public ICollection<SaleReturnUnit> Units { get; } = [];
}
