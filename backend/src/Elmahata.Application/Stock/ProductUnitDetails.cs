using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

/// <summary>One piece. The cost is null for whoever may not see it.</summary>
public sealed record ProductUnitItem(
    long Id,
    int VariantId,
    string VariantName,
    int BranchId,
    StockLocation Location,
    string Serial1,
    string? Serial2,
    ProductUnitCondition Condition,
    ProductUnitStatus Status,
    decimal? UnitCost,
    string? ConditionNotes,
    DateTime? SoldAtUtc,
    DateTime? WarrantyEndsAtUtc,
    DateTime CreatedAtUtc);

/// <summary>
/// A piece found by its number. Someone who works in one branch gets the piece only when it is in
/// their branch, and is told that it is in another branch otherwise.
/// </summary>
public sealed record UnitLookupResult(bool InOtherBranch, ProductUnitItem? Unit);

/// <summary>One piece on its way in.</summary>
public sealed class UnitBody
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int VariantId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(80, ErrorMessage = ValidationMessages.MaxLength)]
    public string Serial1 { get; init; } = string.Empty;

    [MaxLength(80, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Serial2 { get; init; }

    [EnumDataType(typeof(ProductUnitCondition), ErrorMessage = ValidationMessages.EnumValue)]
    public ProductUnitCondition Condition { get; init; } = ProductUnitCondition.New;

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal UnitCost { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ConditionNotes { get; init; }

    public DateTime? WarrantyEndsAtUtc { get; init; }
}

public sealed class RegisterUnitsBody
{
    /// <summary>Only for users who work in every branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    /// <summary>A purchase, or an opening balance for what the shop already has.</summary>
    [EnumDataType(typeof(StockMovementType), ErrorMessage = ValidationMessages.EnumValue)]
    public StockMovementType Type { get; init; } = StockMovementType.PurchaseIn;

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation Location { get; init; } = StockLocation.Goods;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(1, ErrorMessage = ValidationMessages.MinItems)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public IReadOnlyList<UnitBody>? Units { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }
}

public sealed class MoveUnitRequest
{
    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation To { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }
}
