using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Terminals;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shifts;

/// <summary>Opening and closing shifts. A closed shift is never changed.</summary>
public sealed class ShiftService
{
    private const string CloseAnyPermission = "Shifts.CloseAny";

    private readonly IAppDbContext _context;
    private readonly IUserLock _userLock;
    private readonly IShiftRowLock _shiftRowLock;
    private readonly ICurrentUser _currentUser;
    private readonly IActivityLogger _activity;
    private readonly IShiftCashCalculator _calculator;
    private readonly PermissionService _permissions;
    private readonly ShiftReader _reader;
    private readonly DrawerReconciliation _drawer;

    public ShiftService(
        IAppDbContext context,
        IUserLock userLock,
        IShiftRowLock shiftRowLock,
        ICurrentUser currentUser,
        IActivityLogger activity,
        IShiftCashCalculator calculator,
        PermissionService permissions,
        ShiftReader reader,
        DrawerReconciliation drawer)
    {
        _context = context;
        _userLock = userLock;
        _shiftRowLock = shiftRowLock;
        _currentUser = currentUser;
        _activity = activity;
        _calculator = calculator;
        _permissions = permissions;
        _reader = reader;
        _drawer = drawer;
    }

    private int UserId =>
        _currentUser.UserId ?? throw new InvalidOperationException("A signed in user is required.");

    /// <summary>Opens a shift for the current user on the terminal of their machine.</summary>
    public async Task<Result<ShiftDetails>> OpenAsync(
        OpenShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The request cannot arrive without a value.
        var openingCash = request.OpeningCash
            ?? throw new ArgumentException("The opening amount is missing.", nameof(request));
        var userId = UserId;
        long shiftId;

        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            // The lock keeps the account from being stopped or moved while the shift is opened.
            await _userLock.AcquireAsync(userId, cancellationToken);
            var cashier = await _context.Users
                .Where(user => user.Id == userId)
                .Select(user => new { user.UserType, user.BranchId, user.IsActive })
                .SingleAsync(cancellationToken);

            if (!cashier.IsActive)
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.CashierDisabled);
            }

            var key = request.MachineKey.Trim();
            var terminal = await _context.Terminals.AsNoTracking()
                .SingleOrDefaultAsync(item => item.MachineKey == key, cancellationToken);

            // The branch is read again, because the token may still name a former one.
            if (terminal is null
                || (cashier.UserType != UserType.Owner && terminal.BranchId != cashier.BranchId))
            {
                return Result<ShiftDetails>.Failure(TerminalErrors.NotFound);
            }

            if (!terminal.IsActive)
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.TerminalInactive);
            }

            if (!await _context.Branches.AnyAsync(
                branch => branch.Id == terminal.BranchId && branch.IsActive,
                cancellationToken))
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.BranchInactive);
            }

            // The owner may have a shift in any branch, so the filter is set aside.
            if (await _context.Shifts
                .IgnoreQueryFilters()
                .AnyAsync(
                    item => item.CashierId == userId && item.Status == ShiftStatus.Open,
                    cancellationToken))
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.AlreadyOpen);
            }

            // A shift that starts during cutover must see the committed finance state before preparing its drawer.
            await _drawer.LockActivationAsync(terminal.BranchId, cancellationToken);
            if (await _drawer.IsActiveAsync(terminal.BranchId, cancellationToken))
            {
                int terminalId = terminal.Id;
                int branchId = terminal.BranchId;
                await _drawer.LockTerminalAsync(terminalId, cancellationToken);
                terminal = await _context.Terminals.AsNoTracking().SingleOrDefaultAsync(
                    item => item.Id == terminalId && item.MachineKey == key && item.BranchId == branchId, cancellationToken);
                if (terminal is null)
                {
                    return Result<ShiftDetails>.Failure(TerminalErrors.NotFound);
                }

                if (!terminal.IsActive)
                {
                    return Result<ShiftDetails>.Failure(ShiftErrors.TerminalInactive);
                }
            }

            if (await _context.Shifts.AnyAsync(
                item => item.TerminalId == terminal.Id && item.Status == ShiftStatus.Open,
                cancellationToken))
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.TerminalBusy);
            }

            var drawer = await _drawer.PrepareAsync(terminal.BranchId, terminal.Id, userId, openingCash,
                request.Notes?.Trim(), cancellationToken, newDrawerName: terminal.Name);
            if (drawer.IsFailure)
            {
                return Result<ShiftDetails>.Failure(drawer.Error);
            }

            var shift = Shift.Open(
                terminal.BranchId,
                terminal.Id,
                userId,
                drawer.Value.AtUtc,
                openingCash);

            // Two saves in one transaction, because the record needs the id of the new shift.
            _context.Shifts.Add(shift);
            await _context.SaveChangesAsync(cancellationToken);
            await _drawer.PostAsync(drawer.Value, shift, userId, cancellationToken);
            Record(
                ActivityActions.ShiftOpened,
                shift,
                new { shift.TerminalId, shift.OpeningCash });
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            shiftId = shift.Id;
        }

        return await _reader.GetAsync(shiftId, cancellationToken);
    }

    /// <summary>
    /// Closes a shift with the money counted in the drawer. A count that differs from the
    /// expected amount needs a note. Every count is recorded, also a refused one.
    /// </summary>
    public async Task<Result<ShiftDetails>> CloseAsync(
        long id,
        CloseShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The request cannot arrive without a value.
        var actualCash = request.ActualCash
            ?? throw new ArgumentException("The counted amount is missing.", nameof(request));
        var userId = UserId;
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            await _shiftRowLock.AcquireAsync(id, cancellationToken);

            var shift = await _context.Shifts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

            // The shift of someone else is answered as if it did not exist.
            if (shift is null
                || (shift.CashierId != userId && !await CanCloseAnyAsync(userId, cancellationToken)))
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.NotFound);
            }

            if (shift.Status == ShiftStatus.Closed)
            {
                return Result<ShiftDetails>.Failure(ShiftErrors.AlreadyClosed);
            }

            var expected = Money.Round2(
                await _calculator.CalculateExpectedAsync(shift, cancellationToken));
            var count = new ShiftCount(actualCash, expected, actualCash - expected, request.Notes);

            if (count.Difference != 0 && count.Notes is null)
            {
                Record(ActivityActions.ShiftCloseRejected, shift, count);
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Result<ShiftDetails>.Failure(ShiftErrors.CloseNoteRequired);
            }

            var drawer = await _drawer.PrepareAsync(shift.BranchId, shift.TerminalId, userId, actualCash,
                count.Notes, cancellationToken, expected);
            if (drawer.IsFailure)
            {
                return Result<ShiftDetails>.Failure(drawer.Error);
            }

            shift.Close(userId, drawer.Value.AtUtc, expected, actualCash, request.Notes);
            await _drawer.PostAsync(drawer.Value, shift, userId, cancellationToken);
            Record(ActivityActions.ShiftClosed, shift, count);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await _reader.GetAsync(id, cancellationToken);
    }

    private async Task<bool> CanCloseAnyAsync(int userId, CancellationToken cancellationToken)
    {
        var access = await _permissions.GetAccessAsync(userId, cancellationToken);

        return access is not null && access.Has(CloseAnyPermission);
    }

    // The record belongs to the branch of the shift.
    private void Record(string action, Shift shift, object newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Shift,
            shift.Id.ToString(CultureInfo.InvariantCulture))
        {
            NewValues = newValues,
            Actor = new ActivityActor(_currentUser.UserId, shift.BranchId),
        });
}
