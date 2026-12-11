using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;

namespace Elmahata.Domain.Sales;

/// <summary>The audit record for a full cancellation of a posted sale.</summary>
public class SaleCancellation : IBranchOwned
{
    public long Id { get; init; }

    public long SaleInvoiceId { get; init; }

    public SaleInvoice SaleInvoice { get; init; } = null!;

    public int BranchId { get; set; }

    public Branch Branch { get; init; } = null!;

    public long ShiftId { get; init; }

    public Shift Shift { get; init; } = null!;

    public DateTime CancelledAtUtc { get; init; }

    public int CancelledById { get; init; }

    public User CancelledBy { get; init; } = null!;

    public string Reason { get; init; } = string.Empty;
}
