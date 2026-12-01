using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;

namespace Elmahata.Application.Users;

/// <summary>Which users to list. Every filter is optional.</summary>
public sealed class UserListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>A part of the full name or of the user name.</summary>
    [MaxLength(150, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    public UserType? UserType { get; init; }

    public bool? IsActive { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}
