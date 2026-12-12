using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Suppliers;

namespace Elmahata.Domain.Purchasing;

/// <summary>Payment to a supplier or cash refund received from a supplier.</summary>
public class SupplierPayment : AuditableEntity, IBranchOwned
{
    public long Id { get; init; }

    public string Number { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public int SupplierId { get; init; }

    public Supplier Supplier { get; init; } = null!;

    public SupplierPaymentDirection Direction { get; init; }

    public int PaymentMethodId { get; init; }

    public PaymentMethod PaymentMethod { get; init; } = null!;

    public PaymentMethodKind PaymentMethodKindSnapshot { get; init; }

    public decimal Amount { get; init; }

    public DateTime PaidAtUtc { get; init; }

    public long? ShiftId { get; init; }

    public Shift? Shift { get; init; }

    public long? PurchaseInvoiceId { get; init; }

    public PurchaseInvoice? PurchaseInvoice { get; init; }

    public long? PurchaseReturnId { get; init; }

    public PurchaseReturn? PurchaseReturn { get; init; }

    public string? Reference { get; init; }

    public string? Notes { get; init; }

    public SupplierPaymentStatus Status { get; set; } = SupplierPaymentStatus.Posted;

    public DateTime? VoidedAtUtc { get; set; }

    public int? VoidedById { get; set; }

    public User? VoidedBy { get; set; }

    public string? VoidReason { get; set; }
}
