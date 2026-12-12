using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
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
    private readonly ICustomerBalanceLock _balanceLock;
    private readonly IDocumentNumberService _numbers;

    public SalePostingPayments(IAppDbContext context, ICustomerBalanceLock balanceLock, IDocumentNumberService numbers)
    {
        _context = context;
        _balanceLock = balanceLock;
        _numbers = numbers;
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

    internal async Task<CustomerBranchBalance?> LockBalanceAsync(
        int? customerId, int branchId, CancellationToken cancellationToken)
    {
        if (customerId is not int id)
        {
            return null;
        }

        await _balanceLock.AcquireAsync(id, branchId, cancellationToken);
        return await _context.CustomerBranchBalances.SingleOrDefaultAsync(
            balance => balance.BranchId == branchId && balance.CustomerId == id, cancellationToken);
    }

    internal async Task<IReadOnlyList<CustomerPayment>> WriteAsync(
        SaleInvoice invoice,
        IReadOnlyList<SaleReceiptDraft> paymentDrafts,
        CustomerBranchBalance? balance,
        CancellationToken cancellationToken)
    {
        if (invoice.CustomerId is int id && invoice.Total > 0m)
        {
            if (balance is null)
            {
                balance = new CustomerBranchBalance { CustomerId = id, BranchId = invoice.BranchId };
                _context.CustomerBranchBalances.Add(balance);
            }

            Append(balance, invoice, CustomerEntryKind.Sale, invoice.Total, payment: null);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var receipts = new List<CustomerPayment>(paymentDrafts.Count);
        foreach (var draft in paymentDrafts)
        {
            var number = await _numbers.NextAsync(invoice.BranchId, DocumentType.CustomerPayment, cancellationToken);
            var receipt = new CustomerPayment
            {
                Number = number.Text,
                BranchId = invoice.BranchId,
                ShiftId = invoice.ShiftId,
                PostedById = invoice.PostedById,
                PostedAtUtc = invoice.PostedAtUtc,
                CustomerId = invoice.CustomerId,
                InvoiceId = invoice.Id,
                Direction = CustomerPaymentDirection.Receipt,
                Purpose = CustomerPaymentPurpose.InvoiceReceipt,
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
                Append(balance, invoice, CustomerEntryKind.Receipt, receipt.Amount, receipt);
            }

            // Ledger IDs follow the successive balances, including split tender on one invoice.
            await _context.SaveChangesAsync(cancellationToken);
        }

        return receipts;
    }

    private void Append(
        CustomerBranchBalance balance,
        SaleInvoice invoice,
        CustomerEntryKind kind,
        decimal amount,
        CustomerPayment? payment)
    {
        decimal signed = CustomerLedgerRules.SignedAmount(kind, amount);
        balance.Balance = CustomerLedgerRules.NextBalance(balance.Balance, signed);
        balance.UpdatedAtUtc = invoice.PostedAtUtc;

        _context.CustomerEntries.Add(new CustomerEntry
        {
            CustomerId = balance.CustomerId,
            BranchId = invoice.BranchId,
            BranchBalance = balance,
            Kind = kind,
            SignedAmount = signed,
            BalanceAfter = balance.Balance,
            OccurredAtUtc = invoice.PostedAtUtc,
            CreatedById = invoice.PostedById,
            SaleInvoiceId = kind == CustomerEntryKind.Sale ? invoice.Id : null,
            Payment = payment,
        });
    }
}
