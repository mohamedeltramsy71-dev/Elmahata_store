using Elmahata.Application.Abstractions;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Customers;

/// <summary>Updates a locked branch balance and appends the matching ledger entry together.</summary>
public sealed class CustomerLedgerWriter
{
    private readonly IAppDbContext _context;
    private readonly ICustomerBalanceLock _balanceLock;

    public CustomerLedgerWriter(IAppDbContext context, ICustomerBalanceLock balanceLock)
    {
        _context = context;
        _balanceLock = balanceLock;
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

    internal CustomerBranchBalance CreateBalance(int customerId, int branchId)
    {
        var balance = new CustomerBranchBalance { CustomerId = customerId, BranchId = branchId };
        _context.CustomerBranchBalances.Add(balance);
        return balance;
    }

    internal void AppendSale(CustomerBranchBalance balance, SaleInvoice invoice)
    {
        decimal signed = CustomerLedgerRules.SignedAmount(CustomerEntryKind.Sale, invoice.Total);
        Append(balance, CustomerEntryKind.Sale, signed, invoice.PostedAtUtc, invoice.PostedById, invoice.Id, null, null);
    }

    internal void AppendReturn(CustomerBranchBalance balance, SaleReturn ret)
    {
        decimal signed = CustomerLedgerRules.SignedAmount(CustomerEntryKind.Return, ret.TotalCredit);
        Append(balance, CustomerEntryKind.Return, signed, ret.PostedAtUtc, ret.PostedById, null, null, null, returnId: ret.Id);
    }

    internal void AppendCancellation(CustomerBranchBalance balance, SaleCancellation cancellation, CustomerEntry original) =>
        Append(balance, CustomerEntryKind.Reversal, CustomerLedgerRules.Reverse(original.SignedAmount),
            cancellation.CancelledAtUtc, cancellation.CancelledById, null, null, original.Id, cancellationId: cancellation.Id);

    internal void AppendPayment(CustomerBranchBalance balance, CustomerPayment payment, CustomerEntry? original = null)
    {
        var kind = original is not null
            ? CustomerEntryKind.Reversal
            : payment.Direction == CustomerPaymentDirection.Receipt ? CustomerEntryKind.Receipt : CustomerEntryKind.Refund;
        decimal signed = original is null
            ? CustomerLedgerRules.SignedAmount(kind, payment.Amount)
            : CustomerLedgerRules.Reverse(original.SignedAmount);

        Append(balance, kind, signed, payment.PostedAtUtc, payment.PostedById, null, payment, original?.Id);
    }

    internal void AppendShippingEffect(CustomerBranchBalance balance, ShippingCustomerEffect effect)
    {
        var kind = effect.Kind switch
        {
            ShippingCustomerEffectKind.CodAssigned => CustomerEntryKind.CodAssigned,
            ShippingCustomerEffectKind.CodReleased => CustomerEntryKind.CodReleased,
            ShippingCustomerEffectKind.RefusalCharge => CustomerEntryKind.RefusalCharge,
            _ => throw new ArgumentOutOfRangeException(nameof(effect)),
        };
        var signed = CustomerLedgerRules.SignedAmount(kind, Math.Abs(effect.SignedAmount));
        if (effect.CustomerId != balance.CustomerId || effect.BranchId != balance.BranchId || effect.SignedAmount != signed)
        {
            throw new InvalidOperationException("The shipping effect must match the customer balance and its direction.");
        }

        Append(balance, kind, signed, effect.CreatedAtUtc, effect.CreatedById, null, null, null, shippingEffect: effect);
    }

    private void Append(
        CustomerBranchBalance balance,
        CustomerEntryKind kind,
        decimal signed,
        DateTime postedAtUtc,
        int postedById,
        long? invoiceId,
        CustomerPayment? payment,
        long? originalEntryId,
        long? returnId = null,
        long? cancellationId = null,
        ShippingCustomerEffect? shippingEffect = null)
    {
        balance.Balance = CustomerLedgerRules.NextBalance(balance.Balance, signed);
        balance.UpdatedAtUtc = postedAtUtc;

        _context.CustomerEntries.Add(new CustomerEntry
        {
            CustomerId = balance.CustomerId,
            BranchId = balance.BranchId,
            BranchBalance = balance,
            Kind = kind,
            SignedAmount = signed,
            BalanceAfter = balance.Balance,
            OccurredAtUtc = postedAtUtc,
            CreatedById = postedById,
            SaleInvoiceId = invoiceId,
            SaleReturnId = returnId,
            CancellationId = cancellationId,
            ShippingEffect = shippingEffect,
            Payment = payment,
            ReversalOfEntryId = originalEntryId,
        });
    }
}
