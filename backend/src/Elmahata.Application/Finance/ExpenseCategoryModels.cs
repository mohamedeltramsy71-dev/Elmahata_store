using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

public sealed class CreateExpenseCategoryRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;
}

public sealed class UpdateExpenseCategoryRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    public bool? IsActive { get; init; }
}

public sealed record ExpenseCategoryDetails(int Id, int BranchId, string Name, ExpenseKind? SystemKind, bool IsActive);
