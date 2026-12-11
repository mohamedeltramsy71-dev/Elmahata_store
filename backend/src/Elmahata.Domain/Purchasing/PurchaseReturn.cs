using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Suppliers;

namespace Elmahata.Domain.Purchasing;

/// <summary>Return against a posted purchase invoice in the same branch.</summary>
public class PurchaseReturn : AuditableEntity, IBranchOwned
{
    public long Id { get; init; }

    public string Number { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public long PurchaseInvoiceId { get; init; }

    public PurchaseInvoice PurchaseInvoice { get; init; } = null!;

    public int SupplierId { get; init; }

    public Supplier Supplier { get; init; } = null!;

    public DateTime ReturnDateUtc { get; init; }

    public decimal Total { get; init; }

    public string Reason { get; init; } = null!;

    public long? RefundPaymentId { get; set; }

    public SupplierPayment? RefundPayment { get; set; }

    public ICollection<PurchaseReturnLine> Lines { get; } = [];
}
