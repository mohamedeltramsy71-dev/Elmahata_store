using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

/// <summary>Starts a count of one location of a branch.</summary>
public sealed class StartStockCountRequest
{
    /// <summary>Only for users who work in every branch. Everyone else counts their own branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public StockLocation Location { get; init; }

    public StockCountScope Scope { get; init; }

    /// <summary>For a count of a category. Its sub categories are counted too.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CategoryId { get; init; }

    /// <summary>For a count of chosen variants.</summary>
    public IReadOnlyList<int>? VariantIds { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }
}

public sealed class StockCountListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public StockCountStatus? Status { get; init; }

    public StockLocation? Location { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}
