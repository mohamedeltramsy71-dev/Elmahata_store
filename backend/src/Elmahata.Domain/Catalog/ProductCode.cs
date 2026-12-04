namespace Elmahata.Domain.Catalog;

/// <summary>A code that leads to one variant. Deactivated, never deleted or reused.</summary>
public class ProductCode
{
    public int Id { get; set; }

    public int VariantId { get; set; }

    public ProductVariant Variant { get; set; } = null!;

    public string Code { get; set; } = string.Empty;

    public ProductCodeType CodeType { get; set; }

    /// <summary>The code printed on labels by default.</summary>
    public bool IsPrimary { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }

    public int? CreatedById { get; set; }
}
