using Elmahata.Domain.Terminals;

namespace Elmahata.Domain.Printing;

/// <summary>The printer a terminal uses for one kind of printing.</summary>
public class TerminalPrinter
{
    public int Id { get; set; }

    public int TerminalId { get; set; }

    public Terminal Terminal { get; set; } = null!;

    public PrintKind Kind { get; set; }

    /// <summary>The printer name as Windows shows it on that machine.</summary>
    public string PrinterName { get; set; } = string.Empty;

    /// <summary>Null means the branch's default profile.</summary>
    public int? PrintProfileId { get; set; }

    public PrintProfile? PrintProfile { get; set; }
}
