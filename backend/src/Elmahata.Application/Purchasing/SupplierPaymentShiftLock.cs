using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>Uses the drawer lock shared with shift closing for supplier money linked to a shift.</summary>
public sealed class SupplierPaymentShiftLock
{
    private readonly IAppDbContext _context;
    private readonly IShiftRowLock _shifts;

    public SupplierPaymentShiftLock(IAppDbContext context, IShiftRowLock shifts)
    {
        _context = context;
        _shifts = shifts;
    }

    internal async Task<Error?> CheckOpenAsync(int branchId, long? shiftId, CancellationToken cancellationToken)
    {
        if (shiftId is not long id)
        {
            return null;
        }

        await _shifts.AcquireAsync(id, cancellationToken);
        var shift = await _context.Shifts.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.Id == id && item.BranchId == branchId)
            .Select(item => new { item.ClosedAtUtc }).SingleOrDefaultAsync(cancellationToken);

        return shift is null ? PurchaseInvoiceErrors.ShiftNotFound
            : shift.ClosedAtUtc is not null ? PurchaseInvoiceErrors.ShiftClosed : null;
    }

    internal Task LockForReversalAsync(long? shiftId, CancellationToken cancellationToken) =>
        shiftId is long id ? _shifts.AcquireAsync(id, cancellationToken) : Task.CompletedTask;
}
