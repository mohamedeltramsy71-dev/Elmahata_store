using Elmahata.Domain.Printing;

namespace Elmahata.Application.Printing;

/// <summary>The printer of a terminal for one kind of printing, as it is saved.</summary>
public sealed record TerminalPrinterDetails(PrintKind Kind, string PrinterName, int? PrintProfileId);

/// <summary>A printer with the template it prints with now.</summary>
public sealed record TerminalPrintSetting(
    string PrinterName,
    int? PrintProfileId,
    PrintProfileDetails? Profile);

/// <summary>Everything a terminal needs to print. A kind without a printer is empty.</summary>
public sealed record TerminalPrintConfig(
    int TerminalId,
    int BranchId,
    TerminalPrintSetting? BarcodeLabel,
    TerminalPrintSetting? Receipt);
