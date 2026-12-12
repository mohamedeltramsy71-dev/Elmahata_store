using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shifts;

namespace Elmahata.Domain.Customers;

/// <summary>A posted receipt or refund through a single payment method.</summary>
public class CustomerPayment : AuditableEntity, IBranchOwned
{
    public long Id { get; init; }

    public string Number { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public DateTime PostedAtUtc { get; init; }

    public int PostedById { get; init; }

    public User PostedBy { get; init; } = null!;

    public long ShiftId { get; init; }

    public Shift Shift { get; init; } = null!;

    public int? CustomerId { get; init; }

    public Customer? Customer { get; init; }

    public CustomerPaymentDirection Direction { get; init; }

    public CustomerPaymentPurpose Purpose { get; init; }

    public int PaymentMethodId { get; init; }

    public PaymentMethod PaymentMethod { get; init; } = null!;

    public PaymentMethodKind PaymentMethodKindSnapshot { get; init; }

    public string PaymentMethodNameSnapshot { get; init; } = string.Empty;

    public decimal Amount { get; init; }

    public string? WalletReference { get; init; }

    public long? InvoiceId { get; init; }

    public SaleInvoice? Invoice { get; init; }

    public long? ReturnId { get; init; }

    public SaleReturn? Return { get; init; }

    public long? ExchangeId { get; init; }

    public Exchange? Exchange { get; init; }

    public long? CancellationId { get; init; }

    public SaleCancellation? Cancellation { get; init; }

    public long? ReversalOfPaymentId { get; init; }

    public CustomerPayment? ReversalOfPayment { get; init; }

    public string? Reason { get; init; }
}
