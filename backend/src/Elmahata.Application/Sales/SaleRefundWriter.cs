using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public sealed class SaleRefundWriter
{
    private readonly IAppDbContext _context;
    private readonly SalePostingPayments _payments;
    private readonly CustomerLedgerWriter _ledger;
    private readonly IDocumentNumberService _numbers;
    internal PaymentMoneyPosting Money => _payments.Money;

    public SaleRefundWriter(
        IAppDbContext context, SalePostingPayments payments, CustomerLedgerWriter ledger, IDocumentNumberService numbers)
    {
        _context = context;
        _payments = payments;
        _ledger = ledger;
        _numbers = numbers;
    }

    internal Task<Result<IReadOnlyList<SaleReceiptDraft>>> PrepareAsync(
        PostSalePaymentRequest? refund, CancellationToken cancellationToken) =>
        _payments.LoadAsync(refund is null ? [] : [refund], cancellationToken);

    internal static Error? CheckRefund(decimal credit, decimal offset, decimal? balance, decimal refund)
    {
        try
        {
            CustomerLedgerRules.ValidateReturnRefund(credit, offset, balance, refund);
            return null;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Error.Conflict("مبلغ الرد يتجاوز المستحق أو لا يسوّي المبلغ المطلوب.", "sale_refund_invalid");
        }
    }

    internal async Task<CustomerPayment?> WriteAsync(
        SaleReturn ret, SaleReceiptDraft? draft, CustomerBranchBalance? balance, long? exchangeId,
        PaymentMoneyPosting.Preparation? posting, CancellationToken cancellationToken)
    {
        if (draft is null)
        {
            return null;
        }

        var number = await _numbers.NextAsync(ret.BranchId, DocumentType.CustomerPayment, cancellationToken);
        var payment = new CustomerPayment
        {
            Number = number.Text,
            BranchId = ret.BranchId,
            ShiftId = ret.ShiftId,
            PostedById = ret.PostedById,
            PostedAtUtc = posting?.Account is null ? ret.PostedAtUtc : posting.AtUtc,
            CustomerId = ret.CustomerId,
            ReturnId = ret.Id,
            ExchangeId = exchangeId,
            Direction = CustomerPaymentDirection.Refund,
            Purpose = exchangeId.HasValue ? CustomerPaymentPurpose.ExchangeDifference : CustomerPaymentPurpose.ReturnRefund,
            PaymentMethodId = draft.Method.Id,
            PaymentMethodNameSnapshot = draft.Method.Name,
            PaymentMethodKindSnapshot = draft.Method.Kind,
            Amount = draft.Request.Amount,
            WalletReference = string.IsNullOrWhiteSpace(draft.Request.WalletReference) ? null : draft.Request.WalletReference.Trim(),
            Reason = ret.Reason,
        };
        await SaveAsync(payment, balance, original: null, posting!, cancellationToken);
        return payment;
    }

    internal async Task ReverseAsync(
        SaleCancellation cancellation, CustomerPayment original, CustomerBranchBalance? balance,
        CustomerEntry? originalEntry, string? walletReference, PaymentMoneyPosting.Preparation posting,
        CancellationToken cancellationToken)
    {
        var number = await _numbers.NextAsync(cancellation.BranchId, DocumentType.CustomerPayment, cancellationToken);
        var payment = new CustomerPayment
        {
            Number = number.Text,
            BranchId = cancellation.BranchId,
            ShiftId = cancellation.ShiftId,
            PostedById = cancellation.CancelledById,
            PostedAtUtc = posting.Account is null ? cancellation.CancelledAtUtc : posting.AtUtc,
            CustomerId = original.CustomerId,
            CancellationId = cancellation.Id,
            ReversalOfPaymentId = original.Id,
            Direction = CustomerPaymentDirection.Refund,
            Purpose = CustomerPaymentPurpose.Reversal,
            PaymentMethodId = original.PaymentMethodId,
            PaymentMethodNameSnapshot = original.PaymentMethodNameSnapshot,
            PaymentMethodKindSnapshot = original.PaymentMethodKindSnapshot,
            Amount = original.Amount,
            WalletReference = walletReference,
            Reason = cancellation.Reason,
        };
        await SaveAsync(payment, balance, originalEntry, posting, cancellationToken);
    }

    private async Task SaveAsync(
        CustomerPayment payment, CustomerBranchBalance? balance, CustomerEntry? original,
        PaymentMoneyPosting.Preparation posting, CancellationToken cancellationToken)
    {
        CustomerPaymentRules.Validate(payment);
        _context.CustomerPayments.Add(payment);
        if (balance is not null)
        {
            _ledger.AppendPayment(balance, payment, original);
        }

        await _context.SaveChangesAsync(cancellationToken);
        await Money.PostAsync(posting, payment, cancellationToken);
        if (posting.Account is not null)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
