using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Suppliers;

namespace Elmahata.Domain.Purchasing;

/// <summary>Posted purchase invoice for a branch. Never edited after posting; cancel or return instead.</summary>
public class PurchaseInvoice : AuditableEntity, IBranchOwned
{
    public long Id { get; init; }

    public string Number { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public int SupplierId { get; init; }

    public Supplier Supplier { get; init; } = null!;

    public string? SupplierInvoiceNo { get; init; }

    public DateTime InvoiceDateUtc { get; init; }

    public decimal Total { get; init; }

    public decimal PaidAtCreation { get; init; }

    public int? PaymentMethodId { get; init; }

    public PaymentMethod? PaymentMethod { get; init; }

    public long? SupplierPaymentId { get; set; }

    public SupplierPayment? SupplierPayment { get; set; }

    public PurchaseInvoiceStatus Status { get; set; } = PurchaseInvoiceStatus.Posted;

    public DateTime? CancelledAtUtc { get; set; }

    public int? CancelledById { get; set; }

    public User? CancelledBy { get; set; }

    public string? CancelReason { get; set; }

    public string? Notes { get; init; }

    public ICollection<PurchaseInvoiceLine> Lines { get; } = [];
}
