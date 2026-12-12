using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Finance;

public sealed class CreateWalletRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int PaymentMethodId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string WalletKey { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;
}

public sealed class UpdateWalletRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    public bool? IsActive { get; init; }
}

public sealed record WalletDetails(long Id, int BranchId, int PaymentMethodId, string PaymentMethodName,
    string WalletKey, string Name, decimal Balance, bool IsActive);
