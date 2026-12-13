using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Finance;

public sealed class FinanceActivationRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<OpeningDrawerRequest?>? Drawers { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<OpeningWalletRequest?>? Wallets { get; init; }
}

public sealed class OpeningDrawerRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int TerminalId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? Balance { get; init; }
}

public sealed class OpeningWalletRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int PaymentMethodId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Key { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Name { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? Balance { get; init; }
}

public sealed record FinanceActivationStatus(int BranchId, bool IsActive, DateTime? StartedAtUtc, int? ActivatedById);
