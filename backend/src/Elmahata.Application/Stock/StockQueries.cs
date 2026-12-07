using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

public sealed class StockListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Only for users who work in every branch. Everyone else sees their own branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    /// <summary>Words of the name or of the values. Every word must match.</summary>
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Q { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CategoryId { get; init; }

    /// <summary>Only variants at or under their reorder level.</summary>
    public bool LowOnly { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}

public sealed class MovementListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? VariantId { get; init; }

    [EnumDataType(typeof(StockMovementType), ErrorMessage = ValidationMessages.EnumValue)]
    public StockMovementType? Type { get; init; }

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation? Location { get; init; }

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}

public sealed class MovementSummaryQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? VariantId { get; init; }

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }
}
