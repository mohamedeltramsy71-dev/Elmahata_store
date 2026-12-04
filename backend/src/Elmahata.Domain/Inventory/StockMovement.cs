using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Imports;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Shifts;

namespace Elmahata.Domain.Inventory;

/// <summary>One line of the stock ledger. Lines are only added, never changed or deleted.</summary>
public class StockMovement : IBranchOwned, IAppendOnly
{
    public long Id { get; init; }

    public int VariantId { get; init; }

    public ProductVariant Variant { get; init; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public StockLocation Location { get; init; }

    public StockMovementType Type { get; init; }

    /// <summary>Positive for stock coming in, negative for stock going out, never zero.</summary>
    public int QuantityChange { get; init; }

    public int QuantityAfter { get; init; }

    public decimal UnitCost { get; init; }

    public bool CostUnknown { get; init; }

    /// <summary>A sale beyond the stock, allowed to the owner only.</summary>
    public bool IsNegativeOverride { get; init; }

    public DocumentType? SourceType { get; init; }

    public long? SourceId { get; init; }

    public long? SourceLineId { get; init; }

    public long? ProductUnitId { get; init; }

    public ProductUnit? ProductUnit { get; init; }

    /// <summary>Links the two sides of a transfer between goods and storage.</summary>
    public Guid? TransferGroupId { get; init; }

    public long? ShiftId { get; init; }

    public Shift? Shift { get; init; }

    public long? ImportBatchId { get; init; }

    public ImportBatch? ImportBatch { get; init; }

    public string? Reason { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public int? CreatedById { get; init; }

    public User? CreatedBy { get; init; }
}
