using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

public sealed class AddProductCodeRequest
{
    /// <summary>Blank means the server gives the next internal code.</summary>
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Code { get; init; }

    /// <summary>Blank means a barcode.</summary>
    public ProductCodeType? CodeType { get; init; }

    /// <summary>The code printed on labels. The first active code of a variant gets it anyway.</summary>
    public bool IsPrimary { get; init; }
}

public sealed class VariantLookupQuery
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Code { get; init; } = string.Empty;
}

public sealed class VariantSearchQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Words of the name or of the values. Every word must match.</summary>
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Q { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}
