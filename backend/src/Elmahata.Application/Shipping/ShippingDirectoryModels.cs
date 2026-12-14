using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Shipping;

public class CreateShippingCompanyRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(30, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Phone { get; init; }

    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ContactName { get; init; }
}

public sealed class UpdateShippingCompanyRequest : CreateShippingCompanyRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(8, ErrorMessage = "نسخة سجل الشركة غير صالحة.")]
    [MaxLength(8, ErrorMessage = "نسخة سجل الشركة غير صالحة.")]
    public byte[] RowVersion { get; init; } = [];
}

public sealed class ShippingCompanyListQuery
{
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    public bool IncludeInactive { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed record ShippingCompanyDetails(
    int Id, string Name, string? Phone, string? ContactName, bool IsActive, byte[] RowVersion);

public sealed record GovernorateDetails(int Id, string Code, string NameAr, bool IsActive);
