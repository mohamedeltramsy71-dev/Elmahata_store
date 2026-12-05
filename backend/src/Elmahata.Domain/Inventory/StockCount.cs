using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>A counting session of one location in a branch.</summary>
public class StockCount : AuditableEntity, IBranchOwned
{
    public int Id { get; set; }

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public StockLocation Location { get; set; }

    public string Number { get; set; } = string.Empty;

    public StockCountScope Scope { get; set; }

    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    public StockCountStatus Status { get; set; }

    public DateTime StartedAtUtc { get; set; }

    public int StartedById { get; set; }

    public DateTime? PostedAtUtc { get; set; }

    public int? PostedById { get; set; }

    public string? Notes { get; set; }

    public ICollection<StockCountLine> Lines { get; } = [];
}
