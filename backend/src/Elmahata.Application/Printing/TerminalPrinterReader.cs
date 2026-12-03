using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Printing;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Printing;

/// <summary>
/// Reads the printers of a terminal. Staff only reach the terminals of their own branch.
/// </summary>
public sealed class TerminalPrinterReader
{
    private readonly IAppDbContext _context;

    public TerminalPrinterReader(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<Result<IReadOnlyList<TerminalPrinterDetails>>> ListAsync(
        int terminalId,
        CancellationToken cancellationToken = default)
    {
        if (!await _context.Terminals.AnyAsync(item => item.Id == terminalId, cancellationToken))
        {
            return Result<IReadOnlyList<TerminalPrinterDetails>>.Failure(TerminalPrinterErrors.TerminalNotFound);
        }

        return Result<IReadOnlyList<TerminalPrinterDetails>>.Success(
            await ReadPrintersAsync(terminalId, cancellationToken));
    }

    /// <summary>
    /// The printers with the template each one prints with. A printer without a template, or
    /// whose template has been stopped, uses the default template of the branch.
    /// </summary>
    public async Task<Result<TerminalPrintConfig>> GetConfigAsync(
        int terminalId,
        CancellationToken cancellationToken = default)
    {
        var terminal = await _context.Terminals
            .AsNoTracking()
            .Where(item => item.Id == terminalId)
            .Select(item => new { item.Id, item.BranchId })
            .SingleOrDefaultAsync(cancellationToken);

        if (terminal is null)
        {
            return Result<TerminalPrintConfig>.Failure(TerminalPrinterErrors.TerminalNotFound);
        }

        var printers = await ReadPrintersAsync(terminalId, cancellationToken);
        var label = await SettingAsync(
            printers.FirstOrDefault(item => item.Kind == PrintKind.BarcodeLabel),
            PrintKind.BarcodeLabel,
            terminal.BranchId,
            cancellationToken);
        var receipt = await SettingAsync(
            printers.FirstOrDefault(item => item.Kind == PrintKind.Receipt),
            PrintKind.Receipt,
            terminal.BranchId,
            cancellationToken);

        return Result<TerminalPrintConfig>.Success(
            new TerminalPrintConfig(terminal.Id, terminal.BranchId, label, receipt));
    }

    private async Task<List<TerminalPrinterDetails>> ReadPrintersAsync(
        int terminalId,
        CancellationToken cancellationToken) =>
        await _context.TerminalPrinters
            .AsNoTracking()
            .Where(item => item.TerminalId == terminalId)
            .OrderBy(item => item.Kind)
            .Select(item => new TerminalPrinterDetails(item.Kind, item.PrinterName, item.PrintProfileId))
            .ToListAsync(cancellationToken);

    private async Task<TerminalPrintSetting?> SettingAsync(
        TerminalPrinterDetails? printer,
        PrintKind kind,
        int branchId,
        CancellationToken cancellationToken)
    {
        if (printer is null)
        {
            return null;
        }

        PrintProfileDetails? profile = null;

        if (printer.PrintProfileId is int profileId)
        {
            profile = await _context.PrintProfiles
                .AsNoTracking()
                .Where(item => item.Id == profileId && item.Kind == kind && item.IsActive)
                .Select(PrintProfileMapping.Projection)
                .SingleOrDefaultAsync(cancellationToken);
        }

        profile ??= await _context.PrintProfiles
            .AsNoTracking()
            .Where(item => item.BranchId == branchId && item.Kind == kind && item.IsDefault)
            .Select(PrintProfileMapping.Projection)
            .SingleOrDefaultAsync(cancellationToken);

        return new TerminalPrintSetting(printer.PrinterName, printer.PrintProfileId, profile);
    }
}
