using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Printing;
using Elmahata.Domain.Terminals;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Printing;

/// <summary>
/// Setting the printer a terminal uses for each kind of printing. A terminal has at most one
/// printer of each kind, and a stopped terminal is not changed.
/// </summary>
public sealed class TerminalPrinterService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly ICurrentUser _currentUser;

    public TerminalPrinterService(
        IAppDbContext context,
        IActivityLogger activity,
        ICurrentUser currentUser)
    {
        _context = context;
        _activity = activity;
        _currentUser = currentUser;
    }

    /// <summary>Sets or replaces the printer of one kind. The kind is "barcodeLabel" or "receipt".</summary>
    public async Task<Result<TerminalPrinterDetails>> SetAsync(
        int terminalId,
        string kindName,
        SetTerminalPrinterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TryParseKind(kindName, out var kind))
        {
            return Result<TerminalPrinterDetails>.Failure(TerminalPrinterErrors.KindInvalid);
        }

        var terminal = await _context.Terminals
            .SingleOrDefaultAsync(item => item.Id == terminalId, cancellationToken);

        if (terminal is null)
        {
            return Result<TerminalPrinterDetails>.Failure(TerminalPrinterErrors.TerminalNotFound);
        }

        if (!terminal.IsActive)
        {
            return Result<TerminalPrinterDetails>.Failure(TerminalPrinterErrors.TerminalInactive);
        }

        if (request.PrintProfileId is int profileId
            && !await _context.PrintProfiles.AnyAsync(
                item => item.Id == profileId
                    && item.Kind == kind
                    && item.BranchId == terminal.BranchId
                    && item.IsActive,
                cancellationToken))
        {
            return Result<TerminalPrinterDetails>.Failure(TerminalPrinterErrors.ProfileUnavailable);
        }

        var name = request.PrinterName.Trim();
        var printer = await _context.TerminalPrinters.SingleOrDefaultAsync(
            item => item.TerminalId == terminalId && item.Kind == kind,
            cancellationToken);
        var before = printer is null ? null : ToDetails(printer);

        if (printer is null)
        {
            printer = new TerminalPrinter { TerminalId = terminalId, Kind = kind };
            _context.TerminalPrinters.Add(printer);
        }

        printer.PrinterName = name;
        printer.PrintProfileId = request.PrintProfileId;

        var after = ToDetails(printer);

        if (after != before)
        {
            Record(ActivityActions.TerminalPrinterChanged, terminal, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<TerminalPrinterDetails>.Success(after);
    }

    /// <summary>The terminal stops printing this kind.</summary>
    public async Task<Result> RemoveAsync(
        int terminalId,
        string kindName,
        CancellationToken cancellationToken = default)
    {
        if (!TryParseKind(kindName, out var kind))
        {
            return Result.Failure(TerminalPrinterErrors.KindInvalid);
        }

        var terminal = await _context.Terminals
            .SingleOrDefaultAsync(item => item.Id == terminalId, cancellationToken);

        if (terminal is null)
        {
            return Result.Failure(TerminalPrinterErrors.TerminalNotFound);
        }

        if (!terminal.IsActive)
        {
            return Result.Failure(TerminalPrinterErrors.TerminalInactive);
        }

        var printer = await _context.TerminalPrinters.SingleOrDefaultAsync(
            item => item.TerminalId == terminalId && item.Kind == kind,
            cancellationToken);

        if (printer is null)
        {
            return Result.Failure(TerminalPrinterErrors.NoPrinter);
        }

        Record(ActivityActions.TerminalPrinterRemoved, terminal, ToDetails(printer), newValues: null);
        _context.TerminalPrinters.Remove(printer);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // Names only, in any letter case. A number is not a kind.
    private static bool TryParseKind(string? name, out PrintKind kind) =>
        Enum.TryParse(name, ignoreCase: true, out kind)
        && Enum.IsDefined(kind)
        && !int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);

    private static TerminalPrinterDetails ToDetails(TerminalPrinter printer) =>
        new(printer.Kind, printer.PrinterName, printer.PrintProfileId);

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
