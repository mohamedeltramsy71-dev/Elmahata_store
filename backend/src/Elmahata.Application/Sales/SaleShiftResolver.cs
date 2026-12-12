using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Shifts;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed class SaleShiftResolver
{
    private readonly IAppDbContext _context;
    private readonly ShiftReader _shifts;
    private readonly IShiftRowLock _shiftLock;

    public SaleShiftResolver(IAppDbContext context, ShiftReader shifts, IShiftRowLock shiftLock)
    {
        _context = context;
        _shifts = shifts;
        _shiftLock = shiftLock;
    }

    internal async Task<Result<Shift>> AcquireAsync(int cashierId, string machineKey, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A cashier sale must run inside the idempotency transaction.");
        }

        string key = machineKey.Trim();
        var terminalId = await _context.Terminals.AsNoTracking()
            .Where(terminal => terminal.MachineKey == key && terminal.IsActive)
            .Select(terminal => (int?)terminal.Id).SingleOrDefaultAsync(cancellationToken);
        if (terminalId is not int terminal)
        {
            return Result<Shift>.Failure(Error.NotFound("جهاز الكاشير غير موجود أو غير نشط.", "sale_terminal_unavailable"));
        }

        var shiftId = await _shifts.GetOpenShiftIdAsync(cashierId, terminal, cancellationToken);
        if (shiftId is not long id)
        {
            return Result<Shift>.Failure(ShiftErrors.NoOpenShift);
        }

        await _shiftLock.AcquireAsync(id, cancellationToken);
        var shift = await _context.Shifts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && item.CashierId == cashierId
                && item.TerminalId == terminal && item.Status == ShiftStatus.Open, cancellationToken);
        if (shift is null)
        {
            return Result<Shift>.Failure(ShiftErrors.NoOpenShift);
        }

        bool terminalStillAvailable = await _context.Terminals.AsNoTracking().AnyAsync(item =>
            item.Id == terminal && item.BranchId == shift.BranchId && item.IsActive && item.MachineKey == key
            && item.Branch.IsActive, cancellationToken);
        return terminalStillAvailable
            ? Result<Shift>.Success(shift)
            : Result<Shift>.Failure(Error.Conflict("جهاز الكاشير أو الفرع غير نشط.", "sale_terminal_unavailable"));
    }
}
