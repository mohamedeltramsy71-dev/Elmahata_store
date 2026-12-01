using System.ComponentModel.DataAnnotations;

namespace Elmahata.Application.Common;

/// <summary>
/// Counted money: not negative, and no fraction smaller than a piaster.
/// A missing value is left to the required check.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class CashAmountAttribute : ValidationAttribute
{
    private const decimal Maximum = 1_000_000_000m;

    public override bool IsValid(object? value) =>
        value is null
        || (value is decimal amount
            && amount >= 0
            && amount <= Maximum
            && decimal.Truncate(amount * 100) == amount * 100);
}
