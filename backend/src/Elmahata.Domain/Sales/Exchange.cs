using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;

namespace Elmahata.Domain.Sales;

/// <summary>A return and a replacement sale linked by their offset.</summary>
public class Exchange : AuditableEntity, IBranchOwned
{
    public long Id { get; init; }

    public string Number { get; set; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public DateTime PostedAtUtc { get; init; }

    public int PostedById { get; init; }

    public User PostedBy { get; init; } = null!;

    public long ShiftId { get; init; }

    public Shift Shift { get; init; } = null!;

    public long ReturnId { get; init; }

    public SaleReturn Return { get; init; } = null!;

    public long ReplacementInvoiceId { get; init; }

    public SaleInvoice ReplacementInvoice { get; init; } = null!;

    public decimal OffsetAmount { get; init; }

    public string Reason { get; init; } = string.Empty;
}
