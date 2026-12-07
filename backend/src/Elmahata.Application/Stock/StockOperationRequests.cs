using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

public enum AdjustDirection : byte
{
    Increase = 1,
    Decrease = 2,
}

public sealed class AdjustStockRequest
{
    /// <summary>Only for users who work in every branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int VariantId { get; init; }

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation Location { get; init; }

    [EnumDataType(typeof(AdjustDirection), ErrorMessage = ValidationMessages.EnumValue)]
    public AdjustDirection Direction { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class TransferStockRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int VariantId { get; init; }

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation From { get; init; }

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation To { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }
}
