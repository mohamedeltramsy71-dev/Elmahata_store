using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>Uses the drawer lock shared with shift closing for supplier money linked to a shift.</summary>
public sealed class SupplierPaymentShiftLock
{
    private readonly IAppDbContext _context;
    private readonly IShiftRowLock _shifts;
    private readonly PaymentMoneyPosting _money;
    private readonly ICurrentUser _user;
    private readonly PermissionService _permissions;

    public SupplierPaymentShiftLock(IAppDbContext context, IShiftRowLock shifts, PaymentMoneyPosting money,
        ICurrentUser user, PermissionService permissions)
    {
        _context = context;
        _shifts = shifts;
        _money = money;
        _user = user;
        _permissions = permissions;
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

    internal Task<bool> IsFinanceActiveAsync(int branchId, CancellationToken token) =>
        _context.FinanceActivations.AnyAsync(a => a.BranchId == branchId, token);

    // The caller has already locked the execution shift and the supplier balance.
    internal async Task<Result<PaymentMoneyPosting.Preparation>> PrepareMoneyAsync(int branchId, long? shiftId,
        PaymentMethodKind kind, int methodId, long? walletAccountId, SupplierPaymentDirection direction, decimal amount,
        long? voidPaymentId, DateTime? requestedAtUtc, CancellationToken token)
    {
        var shift = shiftId is long id
            ? await _context.Shifts.AsNoTracking().SingleOrDefaultAsync(s => s.BranchId == branchId && s.Id == id, token)
            : null;
        if (shift is not null && shift.CashierId != _user.UserId && await IsFinanceActiveAsync(branchId, token)
            && (_user.UserId is not int userId ||
                (await _permissions.GetAccessAsync(userId, token))?.Has("Cashbox.UseOtherDrawer") != true))
        {
            return Result<PaymentMoneyPosting.Preparation>.Failure(
                Error.Forbidden("لا تملك صلاحية استخدام درج كاشير آخر."));
        }

        return await _money.PrepareSupplierAsync(branchId, shift, kind, methodId, walletAccountId, direction, amount,
            voidPaymentId, requestedAtUtc, token);
    }

    internal Task PostMoneyAsync(PaymentMoneyPosting.Preparation preparation, SupplierPayment payment,
        SupplierMoneyEvent sourceEvent, CancellationToken token) =>
        _money.PostSupplierAsync(preparation, payment, _user.UserId ?? 0, sourceEvent, token);
}
