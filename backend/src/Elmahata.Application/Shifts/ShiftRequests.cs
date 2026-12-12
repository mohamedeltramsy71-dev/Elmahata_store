using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Shifts;

public sealed class OpenShiftRequest
{
    /// <summary>The key of the machine the cashier is working on.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string MachineKey { get; init; } = string.Empty;

    /// <summary>The money in the drawer at the start.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? OpeningCash { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }
}

public sealed class CloseShiftRequest
{
    private readonly string? _notes;

    /// <summary>The money counted in the drawer.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? ActualCash { get; init; }

    /// <summary>Needed when the count differs from the expected amount. Blank means none.</summary>
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes
    {
        get => _notes;
        init => _notes = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
