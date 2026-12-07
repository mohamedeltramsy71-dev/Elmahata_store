using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

public sealed class UnitListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Only for users who work in every branch. Everyone else sees their own branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? VariantId { get; init; }

    [EnumDataType(typeof(ProductUnitStatus), ErrorMessage = ValidationMessages.EnumValue)]
    public ProductUnitStatus? Status { get; init; }

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation? Location { get; init; }

    /// <summary>Part of either number of the piece.</summary>
    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Q { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}

public sealed class UnitLookupQuery
{
    /// <summary>The whole number, written in any digits.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string Serial { get; init; } = string.Empty;
}
