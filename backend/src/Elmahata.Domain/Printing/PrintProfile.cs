using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Printing;

/// <summary>A label or receipt template of a branch.</summary>
public class PrintProfile : AuditableEntity, IBranchOwned
{
    public int Id { get; set; }

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public PrintKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    public decimal WidthMm { get; set; }

    public decimal? HeightMm { get; set; }

    public bool IsDefault { get; set; }

    public bool IsActive { get; set; } = true;

    public BarcodeLabelSettings? BarcodeLabelSettings { get; set; }

    public ReceiptSettings? ReceiptSettings { get; set; }
}
