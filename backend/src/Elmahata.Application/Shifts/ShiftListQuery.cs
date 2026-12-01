using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Shifts;

namespace Elmahata.Application.Shifts;

/// <summary>Which shifts to list. Every filter is optional, and the given ones all apply.</summary>
public sealed class ShiftListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private const int MaxPage = 1_000_000;

    /// <summary>Shifts opened at this time or later.</summary>
    public DateTime? From { get; set; }

    /// <summary>Shifts opened before this time.</summary>
    public DateTime? To { get; set; }

    public int? BranchId { get; set; }

    public int? TerminalId { get; set; }

    public int? CashierId { get; set; }

    public ShiftStatus? Status { get; set; }

    [Range(1, MaxPage, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; set; } = DefaultPageSize;
}
