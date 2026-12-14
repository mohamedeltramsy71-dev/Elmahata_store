using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;

namespace Elmahata.Domain.Customers;

/// <summary>One immutable entry in the branch-scoped customer ledger.</summary>
public class CustomerEntry : IBranchOwned, IAppendOnly
{
    public long Id { get; init; }

    public int CustomerId { get; init; }

    public int BranchId { get; set; }

    public CustomerBranchBalance BranchBalance { get; init; } = null!;

    public CustomerEntryKind Kind { get; init; }

    public decimal SignedAmount { get; init; }

    public decimal BalanceAfter { get; init; }

    public DateTime OccurredAtUtc { get; init; }

    public int CreatedById { get; init; }

    public User CreatedBy { get; init; } = null!;

    public long? SaleInvoiceId { get; init; }

    public SaleInvoice? SaleInvoice { get; init; }

    public long? SaleReturnId { get; init; }

    public SaleReturn? SaleReturn { get; init; }

    public long? PaymentId { get; init; }

    public CustomerPayment? Payment { get; init; }

    public long? CancellationId { get; init; }

    public SaleCancellation? Cancellation { get; init; }

    public long? ShippingEffectId { get; init; }
    public ShippingCustomerEffect? ShippingEffect { get; init; }

    public long? ReversalOfEntryId { get; init; }

    public CustomerEntry? ReversalOfEntry { get; init; }
}
