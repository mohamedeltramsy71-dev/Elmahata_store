using Elmahata.Domain.Common;

namespace Elmahata.Domain.Suppliers;

/// <summary>Sign and balance rules for the branch-scoped supplier ledger.</summary>
public static class SupplierLedgerRules
{
    /// <summary>Returns the signed ledger amount for a given entry type and positive magnitude.</summary>
    public static decimal SignedAmount(SupplierEntryType type, decimal amount)
    {
        decimal rounded = Money.Round2(amount);

        if (rounded == 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Ledger entry amount cannot be zero.");
        }

        return type switch
        {
            SupplierEntryType.PurchaseInvoice
                or SupplierEntryType.Refund
                or SupplierEntryType.PaymentVoid => RequirePositive(rounded),

            SupplierEntryType.PurchaseReturn
                or SupplierEntryType.Payment
                or SupplierEntryType.InvoiceCancellation => -RequirePositive(rounded),

            SupplierEntryType.OpeningBalance
                or SupplierEntryType.Adjustment => rounded,

            _ => throw new ArgumentOutOfRangeException(nameof(type), "Unknown supplier entry type."),
        };
    }

    /// <summary>Computes the next branch balance after applying a signed ledger amount.</summary>
    public static decimal NextBalance(decimal currentBalance, decimal signedAmount) =>
        Money.Round2(currentBalance + signedAmount);

    private static decimal RequirePositive(decimal value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        return value;
    }
}
