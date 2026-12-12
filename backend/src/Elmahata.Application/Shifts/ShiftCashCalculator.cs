using Elmahata.Application.Abstractions;
using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shifts;

/// <summary>Counts the cash movements attributed to the shift while its drawer is locked.</summary>
public sealed class ShiftCashCalculator : IShiftCashCalculator
{
    private readonly IAppDbContext _context;

    public ShiftCashCalculator(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<decimal> CalculateExpectedAsync(Shift shift, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(shift);
        if (shift.Status == ShiftStatus.Closed)
        {
            return shift.ExpectedCash ?? shift.OpeningCash;
        }

        if (await _context.FinanceActivations.AnyAsync(a => a.BranchId == shift.BranchId, cancellationToken))
        {
            var operationalEntries = from entry in _context.MoneyEntries.AsNoTracking()
                                     join account in _context.MoneyAccounts.AsNoTracking() on entry.AccountId equals account.Id
                                     join transaction in _context.MoneyTransactions.AsNoTracking() on entry.TransactionId equals transaction.Id
                                     where entry.BranchId == shift.BranchId && entry.ShiftId == shift.Id
                                        && account.Kind == AccountKind.Drawer && account.TerminalId == shift.TerminalId
                                        && transaction.Kind != MoneyTransactionKind.Opening
                                        && transaction.Kind != MoneyTransactionKind.CountAdjustment
                                     select entry.SignedAmount;
            return Money.Round2(shift.OpeningCash + await operationalEntries.SumAsync(cancellationToken));
        }

        decimal customerCash = await _context.CustomerPayments.AsNoTracking().Where(payment =>
                payment.BranchId == shift.BranchId && payment.ShiftId == shift.Id
                && payment.PaymentMethodKindSnapshot == PaymentMethodKind.Cash)
            .SumAsync(payment => payment.Direction == CustomerPaymentDirection.Receipt ? payment.Amount : -payment.Amount,
                cancellationToken);

        // Group 3 voids the original supplier document. In an open drawer the net is zero.
        // A void after close never rewrites the closed shift's stored expected cash.
        decimal supplierCash = await _context.SupplierPayments.AsNoTracking().Where(payment =>
                payment.BranchId == shift.BranchId && payment.ShiftId == shift.Id
                && payment.PaymentMethodKindSnapshot == PaymentMethodKind.Cash
                && payment.Status == SupplierPaymentStatus.Posted)
            .SumAsync(payment => payment.Direction == SupplierPaymentDirection.FromSupplier ? payment.Amount : -payment.Amount,
                cancellationToken);

        return Money.Round2(shift.OpeningCash + customerCash + supplierCash);
    }
}
