using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Suppliers;

namespace Elmahata.Application.Suppliers;

public sealed class SupplierListQuery
{
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [EnumDataType(typeof(SupplierKind), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierKind? Kind { get; init; }

    public bool? IsActive { get; init; }

    public int? BranchId { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class CreateSupplierRequest
{
    [EnumDataType(typeof(SupplierKind), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierKind Kind { get; init; } = SupplierKind.Company;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(150, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Phone { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Address { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }

    /// <summary>Required for individual sellers; ignored for company suppliers.</summary>
    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? NationalId { get; init; }
}

public sealed class UpdateSupplierRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(150, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Phone { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Address { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }

    /// <summary>Optional replacement national ID for individual sellers.</summary>
    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? NationalId { get; init; }
}

public sealed record SupplierSummary(
    int Id,
    SupplierKind Kind,
    string Name,
    string? Phone,
    bool IsActive,
    string? NationalIdMasked,
    decimal Balance);

public sealed record SupplierBranchBalanceItem(
    int BranchId,
    string BranchName,
    decimal Balance,
    DateTime UpdatedAtUtc);

public sealed record SupplierDetails(
    int Id,
    SupplierKind Kind,
    string Name,
    string? Phone,
    string? Address,
    string? Notes,
    bool IsActive,
    string? NationalIdMasked,
    bool HasFrontImage,
    bool HasBackImage,
    decimal TotalBalance,
    IReadOnlyList<SupplierBranchBalanceItem> BranchBalances);

public sealed record SupplierIdentityDetails(
    int SupplierId,
    string NationalId,
    bool HasFrontImage,
    bool HasBackImage);

internal sealed record SupplierSnapshot(
    SupplierKind Kind,
    string Name,
    string? Phone,
    string? Address,
    string? Notes,
    bool IsActive,
    string? NationalIdLast4)
{
    public static SupplierSnapshot Of(Supplier supplier) =>
        new(
            supplier.Kind,
            supplier.Name,
            supplier.Phone,
            supplier.Address,
            supplier.Notes,
            supplier.IsActive,
            supplier.Identity?.NationalIdLast4);
}