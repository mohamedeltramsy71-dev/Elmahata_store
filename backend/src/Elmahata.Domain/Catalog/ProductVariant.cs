using Elmahata.Domain.Common;

namespace Elmahata.Domain.Catalog;

/// <summary>A stock keeping unit: what is sold, stocked and labelled.</summary>
public class ProductVariant : AuditableEntity, ISoftDelete
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public Product Product { get; set; } = null!;

    /// <summary>The ordered values, "attributeId=valueId;...". Empty without attributes.</summary>
    public string AttributesKey { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string SearchText { get; set; } = string.Empty;

    public bool IsDefault { get; set; }

    public decimal SalePrice { get; set; }

    /// <summary>The lowest price staff may sell at.</summary>
    public decimal MinSalePrice { get; set; }

    /// <summary>Null means the shop price.</summary>
    public decimal? WebPrice { get; set; }

    public decimal? LastPurchaseCost { get; set; }

    /// <summary>The low stock alert limit. Zero means no alert.</summary>
    public int ReorderLevel { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<ProductVariantValue> Values { get; } = [];

    public ICollection<ProductCode> Codes { get; } = [];

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }
}
