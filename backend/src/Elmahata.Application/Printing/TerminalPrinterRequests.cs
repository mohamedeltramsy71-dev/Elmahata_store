using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Printing;

/// <summary>The printer a terminal uses for one kind of printing.</summary>
public sealed class SetTerminalPrinterRequest
{
    /// <summary>The printer name as Windows shows it on that machine.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string PrinterName { get; init; } = string.Empty;

    /// <summary>Empty means the default template of the branch of the terminal.</summary>
    public int? PrintProfileId { get; init; }
}
