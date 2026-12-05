using Elmahata.Domain.Common;

namespace Elmahata.Domain.Catalog;

/// <summary>A catalog product, shared by every branch. What is sold and stocked is its variants.</summary>
public class Product : AuditableEntity, ISoftDelete
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The normalized name, kept for searching.</summary>
    public string SearchText { get; set; } = string.Empty;

    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    public int? BrandId { get; set; }

    public Brand? Brand { get; set; }

    public string? Description { get; set; }

    /// <summary>Every piece is followed by its IMEI or serial number.</summary>
    public bool IsSerialTracked { get; set; }

    public bool ReturnAllowed { get; set; } = true;

    /// <summary>Null when no period is set.</summary>
    public int? ReturnDays { get; set; }

    public int? ExchangeDays { get; set; }

    public int? WarrantyDays { get; set; }

    public string? PolicyNotes { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<ProductOption> Options { get; } = [];

    public ICollection<ProductVariant> Variants { get; } = [];

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }
}
