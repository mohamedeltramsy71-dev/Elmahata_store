using System.ComponentModel.DataAnnotations;

namespace Elmahata.Application.Common;

/// <summary>
/// A size in millimetres: up to 1000, with no fraction smaller than a hundredth.
/// A missing value is left to the required check.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class MillimetersAttribute : ValidationAttribute
{
    private const decimal Maximum = 1000m;

    /// <summary>Margins and gaps may be zero, but a width or a height may not.</summary>
    public bool AllowZero { get; set; }

    public override bool IsValid(object? value) =>
        value is null
        || (value is decimal size
            && (AllowZero ? size >= 0 : size > 0)
            && size <= Maximum
            && decimal.Truncate(size * 100) == size * 100);
}
