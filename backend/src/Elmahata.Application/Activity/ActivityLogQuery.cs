using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Activity;

/// <summary>Which records to list. Every filter is optional, and the given ones all apply.</summary>
public sealed class ActivityLogQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private const int MaxPage = 1_000_000;

    /// <summary>Records made at this time or later.</summary>
    public DateTime? From { get; set; }

    /// <summary>Records made before this time.</summary>
    public DateTime? To { get; set; }

    public int? UserId { get; set; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Action { get; set; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? EntityType { get; set; }

    [MaxLength(50, ErrorMessage = ValidationMessages.MaxLength)]
    public string? EntityId { get; set; }

    public int? BranchId { get; set; }

    /// <summary>The old and new values are left out of the list unless asked for.</summary>
    public bool IncludeValues { get; set; }

    [Range(1, MaxPage, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; set; } = DefaultPageSize;
}
