using Elmahata.Application.Abstractions;
using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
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
