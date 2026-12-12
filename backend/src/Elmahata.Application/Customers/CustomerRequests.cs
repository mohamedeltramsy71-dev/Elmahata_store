using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Customers;

namespace Elmahata.Application.Customers;

public sealed class CreateCustomerRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(EgyptianPhone.MaxInputLength, ErrorMessage = ValidationMessages.MaxLength)]
    public string Phone { get; init; } = string.Empty;
}

public class CustomerPageQuery
{
    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class CustomerListQuery : CustomerPageQuery
{
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [MaxLength(EgyptianPhone.MaxInputLength, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Phone { get; init; }
}

public sealed class CustomerInvoicesQuery : CustomerPageQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }
}
