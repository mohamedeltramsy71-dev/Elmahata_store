using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

/// <summary>The details written for an attribute, new or existing.</summary>
public abstract class VariantAttributeDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(50, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [Range(0, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int DisplayOrder { get; init; }
}

public sealed class CreateVariantAttributeRequest : VariantAttributeDetailsRequest
{
}

public sealed class UpdateVariantAttributeRequest : VariantAttributeDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}

/// <summary>The details written for one value of an attribute.</summary>
public abstract class VariantAttributeValueRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Value { get; init; } = string.Empty;

    [Range(0, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int DisplayOrder { get; init; }
}

public sealed class CreateVariantAttributeValueRequest : VariantAttributeValueRequest
{
}

public sealed class UpdateVariantAttributeValueRequest : VariantAttributeValueRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}

/// <summary>Which attributes to list.</summary>
public sealed class VariantAttributeListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>A part of the name of the attribute.</summary>
    [MaxLength(50, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}
