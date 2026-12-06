using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

/// <summary>The details written for a category, new or existing.</summary>
public abstract class CategoryDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Null for a main category.</summary>
    public int? ParentId { get; init; }

    [Range(0, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int DisplayOrder { get; init; }
}

public sealed class CreateCategoryRequest : CategoryDetailsRequest
{
}

/// <summary>Replaces every detail, so a category without a parent id becomes a main one.</summary>
public sealed class UpdateCategoryRequest : CategoryDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}
