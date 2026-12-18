using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

internal sealed record SaleReceiptDraft(PostSalePaymentRequest Request, PaymentMethod Method);

public sealed class SalePostingPayments
{
    private const int MaxPayments = 20;
    internal static readonly Error InvalidPayments = Error.Validation("راجع طرق الدفع والمبالغ المدفوعة.", "sale_payments_invalid");

    private readonly IAppDbContext _context;
    private readonly CustomerLedgerWriter _ledger;
    private readonly IDocumentNumberService _numbers;
    internal PaymentMoneyPosting Money { get; }

    public SalePostingPayments(IAppDbContext context, CustomerLedgerWriter ledger, IDocumentNumberService numbers,
        PaymentMoneyPosting money)
    {
        _context = context;
        _ledger = ledger;
        _numbers = numbers;
        Money = money;
    }

    internal async Task<Result<IReadOnlyList<SaleReceiptDraft>>> LoadAsync(
        IReadOnlyList<PostSalePaymentRequest?>? payments, CancellationToken cancellationToken)
    {
        if (payments is null or { Count: 0 })
        {
            return Result<IReadOnlyList<SaleReceiptDraft>>.Success([]);
        }

        var entries = payments.OfType<PostSalePaymentRequest>().ToList();
        if (entries.Count != payments.Count || entries.Count > MaxPayments
            || entries.Any(entry => entry.PaymentMethodId <= 0 || entry.Amount <= 0m))
        {
            return Result<IReadOnlyList<SaleReceiptDraft>>.Failure(InvalidPayments);
        }

        int[] ids = [.. entries.Select(entry => entry.PaymentMethodId).Distinct()];
        var methods = await _context.PaymentMethods.AsNoTracking()
            .Where(method => method.IsActive && ids.Contains(method.Id))
            .ToDictionaryAsync(method => method.Id, cancellationToken);

        if (methods.Count != ids.Length || entries.Any(entry =>
            !string.IsNullOrWhiteSpace(entry.WalletReference) && methods[entry.PaymentMethodId].Kind != PaymentMethodKind.Wallet))
        {
            return Result<IReadOnlyList<SaleReceiptDraft>>.Failure(InvalidPayments);
        }

        return Result<IReadOnlyList<SaleReceiptDraft>>.Success(
            entries.Select(entry => new SaleReceiptDraft(entry, methods[entry.PaymentMethodId])).ToArray());
    }

    internal Task<CustomerBranchBalance?> LockBalanceAsync(
        int? customerId, int branchId, CancellationToken cancellationToken) =>
        _ledger.LockBalanceAsync(customerId, branchId, cancellationToken);

    internal async Task<(IReadOnlyList<CustomerPayment> Receipts, CustomerBranchBalance? Balance)> WriteAsync(
        SaleInvoice invoice,
        IReadOnlyList<SaleReceiptDraft> paymentDrafts,
        CustomerBranchBalance? balance,
        IReadOnlyList<PaymentMoneyPosting.Preparation> postings,
        CancellationToken cancellationToken,
        long? exchangeId = null)
    {
        if (invoice.CustomerId is int id && invoice.Total > 0m)
        {
            if (balance is null)
            {
                balance = _ledger.CreateBalance(id, invoice.BranchId);
            }

            _ledger.AppendSale(balance, invoice);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var receipts = new List<CustomerPayment>(paymentDrafts.Count);
        for (int index = 0; index < paymentDrafts.Count; index++)
        {
            var draft = paymentDrafts[index];
            var posting = postings[index];
            var number = await _numbers.NextAsync(invoice.BranchId, DocumentType.CustomerPayment, cancellationToken);
            var receipt = new CustomerPayment
            {
                Number = number.Text,
                BranchId = invoice.BranchId,
                ShiftId = invoice.ShiftId,
                PostedById = invoice.PostedById,
                PostedAtUtc = posting.Account is null ? invoice.PostedAtUtc : posting.AtUtc,
                CustomerId = invoice.CustomerId,
                InvoiceId = invoice.Id,
                ExchangeId = exchangeId,
                Direction = CustomerPaymentDirection.Receipt,
                Purpose = exchangeId.HasValue ? CustomerPaymentPurpose.ExchangeDifference : CustomerPaymentPurpose.InvoiceReceipt,
                PaymentMethodId = draft.Method.Id,
                PaymentMethodKindSnapshot = draft.Method.Kind,
                PaymentMethodNameSnapshot = draft.Method.Name,
                Amount = draft.Request.Amount,
                WalletReference = string.IsNullOrWhiteSpace(draft.Request.WalletReference) ? null : draft.Request.WalletReference.Trim(),
            };
            CustomerPaymentRules.Validate(receipt);
            _context.CustomerPayments.Add(receipt);
            receipts.Add(receipt);
            if (balance is not null)
            {
                _ledger.AppendPayment(balance, receipt);
            }

            // Ledger IDs follow the successive balances, including split tender on one invoice.
            await _context.SaveChangesAsync(cancellationToken);
            await Money.PostAsync(posting, receipt, cancellationToken);
            if (posting.Account is not null)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
        }

        return (receipts, balance);
    }

    internal static PaymentMoneyPosting.Line MoneyLine(SaleReceiptDraft draft, CustomerPaymentDirection direction) =>
        new(draft.Method.Kind, draft.Method.Id, draft.Request.WalletAccountId, direction, draft.Request.Amount);
}
