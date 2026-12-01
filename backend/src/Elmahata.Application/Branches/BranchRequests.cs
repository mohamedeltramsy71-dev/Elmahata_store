using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Branches;

/// <summary>The details written for a branch, new or existing.</summary>
public abstract class BranchDetailsRequest
{
    private readonly string? _address;
    private readonly string? _phone;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Blank means no address.</summary>
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Address
    {
        get => _address;
        init => _address = Clean(value);
    }

    /// <summary>Blank means no phone number.</summary>
    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Phone
    {
        get => _phone;
        init => _phone = Clean(value);
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class CreateBranchRequest : BranchDetailsRequest
{
}

/// <summary>Replaces every detail, so an address or phone that is left out is cleared.</summary>
public sealed class UpdateBranchRequest : BranchDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}
