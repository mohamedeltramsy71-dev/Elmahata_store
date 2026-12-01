using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Terminals;

/// <summary>
/// Registering and changing cashier machines, which only the owner does. A terminal stays
/// in its branch and is deactivated rather than deleted.
/// </summary>
public sealed class TerminalService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly ICurrentUser _currentUser;

    public TerminalService(IAppDbContext context, IActivityLogger activity, ICurrentUser currentUser)
    {
        _context = context;
        _activity = activity;
        _currentUser = currentUser;
    }

    public async Task<Result<TerminalDetails>> CreateAsync(
        CreateTerminalRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var branchId = await ResolveBranchAsync(request.BranchId, cancellationToken);

        if (branchId is null)
        {
            return Result<TerminalDetails>.Failure(TerminalErrors.BranchUnavailable);
        }

        var machineKey = request.MachineKey.Trim();

        if (await IsKeyTakenAsync(machineKey, exceptTerminalId: null, cancellationToken))
        {
            return Result<TerminalDetails>.Failure(TerminalErrors.MachineKeyTaken);
        }

        var terminal = new Terminal
        {
            BranchId = branchId.Value,
            Name = request.Name.Trim(),
            MachineKey = machineKey,
        };

        // Two saves in one transaction, because the record needs the id of the new terminal.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Terminals.Add(terminal);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.TerminalCreated,
                terminal,
                oldValues: null,
                newValues: TerminalSnapshot.Of(terminal));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<TerminalDetails>.Success(ToDetails(terminal));
    }

    public async Task<Result<TerminalDetails>> UpdateAsync(
        int id,
        UpdateTerminalRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var terminal = await _context.Terminals
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (terminal is null)
        {
            return Result<TerminalDetails>.Failure(TerminalErrors.NotFound);
        }

        var machineKey = request.MachineKey.Trim();

        if (await IsKeyTakenAsync(machineKey, id, cancellationToken))
        {
            return Result<TerminalDetails>.Failure(TerminalErrors.MachineKeyTaken);
        }

        // The request cannot arrive without a value.
        var isActive = request.IsActive ?? terminal.IsActive;

        if (terminal.IsActive
            && !isActive
            && await _context.Shifts.AnyAsync(
                shift => shift.TerminalId == id && shift.Status == ShiftStatus.Open,
                cancellationToken))
        {
            return Result<TerminalDetails>.Failure(TerminalErrors.HasOpenShift);
        }

        var before = TerminalSnapshot.Of(terminal);

        terminal.Name = request.Name.Trim();
        terminal.MachineKey = machineKey;
        terminal.IsActive = isActive;

        var after = TerminalSnapshot.Of(terminal);

        if (after != before)
        {
            Record(ActivityActions.TerminalUpdated, terminal, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<TerminalDetails>.Success(ToDetails(terminal));
    }

    private static TerminalDetails ToDetails(Terminal terminal) =>
        new(terminal.Id, terminal.BranchId, terminal.Name, terminal.MachineKey, terminal.IsActive);

    // Returns null when the branch does not exist or is deactivated.
    private async Task<int?> ResolveBranchAsync(int? requested, CancellationToken cancellationToken)
    {
        if (requested is not int branchId)
        {
            return await _context.Branches
                .Where(branch => branch.IsMain)
                .Select(branch => branch.Id)
                .SingleAsync(cancellationToken);
        }

        var isAvailable = await _context.Branches.AnyAsync(
            branch => branch.Id == branchId && branch.IsActive,
            cancellationToken);

        return isAvailable ? branchId : null;
    }

    // A key is unique across every branch.
    private Task<bool> IsKeyTakenAsync(
        string machineKey,
        int? exceptTerminalId,
        CancellationToken cancellationToken) =>
        _context.Terminals
            .IgnoreQueryFilters()
            .AnyAsync(
                terminal => terminal.MachineKey == machineKey && terminal.Id != exceptTerminalId,
                cancellationToken);

    // The record belongs to the branch of the terminal.
    private void Record(string action, Terminal terminal, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Terminal,
            terminal.Id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
            Actor = new ActivityActor(_currentUser.UserId, terminal.BranchId),
        });
}
