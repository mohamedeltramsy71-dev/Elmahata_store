using Elmahata.Domain.Common;

namespace Elmahata.Domain.Suppliers;

/// <summary>Company-wide supplier record (company or individual seller).</summary>
public class Supplier : AuditableEntity, ISoftDelete
{
    public int Id { get; init; }

    public SupplierKind Kind { get; init; }

    public string Name { get; set; } = null!;

    /// <summary>Required for individual sellers to identify repeat sellers.</summary>
    public string? Phone { get; set; }

    public string? Address { get; set; }

    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public SupplierIdentity? Identity { get; set; }

    public ICollection<SupplierBranchBalance> BranchBalances { get; } = [];
}
