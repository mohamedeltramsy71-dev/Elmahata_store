using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Customers;

/// <summary>Validates the amount, direction, and document links of a payment.</summary>
public static class CustomerPaymentRules
{
    public static void Validate(CustomerPayment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        SalesMoney.Amount(payment.Amount, nameof(payment.Amount));
        ArgumentOutOfRangeException.ThrowIfZero(payment.Amount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(payment.PaymentMethodId);

        bool isReceipt = payment.Direction == CustomerPaymentDirection.Receipt;
        if (!isReceipt && payment.Direction != CustomerPaymentDirection.Refund)
        {
            throw new ArgumentOutOfRangeException(nameof(payment.Direction));
        }

        if (payment.Purpose == CustomerPaymentPurpose.Reversal)
        {
            if (payment.ReversalOfPaymentId is not > 0 || string.IsNullOrWhiteSpace(payment.Reason) ||
                payment.InvoiceId.HasValue || payment.ReturnId.HasValue || payment.ExchangeId.HasValue)
            {
                throw new ArgumentException("A reversal requires its original payment and a reason.", nameof(payment));
            }

            return;
        }

        if (payment.ReversalOfPaymentId.HasValue || payment.CancellationId.HasValue)
        {
            throw new ArgumentException("Only reversals can link to a prior payment or sale cancellation.", nameof(payment));
        }

        bool hasInvoice = payment.InvoiceId.HasValue;
        bool hasReturn = payment.ReturnId.HasValue;
        bool hasExchange = payment.ExchangeId.HasValue;
        bool hasCustomer = payment.CustomerId.HasValue;
        bool valid = payment.Purpose switch
        {
            CustomerPaymentPurpose.InvoiceReceipt => isReceipt && hasInvoice && !hasReturn && !hasExchange,
            CustomerPaymentPurpose.AccountCollection => isReceipt && hasCustomer && !hasInvoice && !hasReturn && !hasExchange,
            CustomerPaymentPurpose.ReturnRefund => !isReceipt && hasReturn && !hasInvoice && !hasExchange,
            CustomerPaymentPurpose.ExchangeDifference => hasExchange && hasInvoice == isReceipt && hasReturn != isReceipt,
            CustomerPaymentPurpose.CreditRefund => !isReceipt && hasCustomer && !hasInvoice && !hasReturn &&
                !hasExchange && !string.IsNullOrWhiteSpace(payment.Reason),
            _ => false,
        };

        if (!valid)
        {
            throw new ArgumentException("The direction and source must match the payment purpose.", nameof(payment));
        }
    }
}
