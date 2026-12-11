using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;

namespace Elmahata.Domain.Sales;

/// <summary>A posted credit for goods or delivery from one original invoice.</summary>
public class SaleReturn : AuditableEntity, IBranchOwned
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

    public long OriginalInvoiceId { get; init; }

    public SaleInvoice OriginalInvoice { get; init; } = null!;

    public int? CustomerId { get; init; }

    public Customer? Customer { get; init; }

    public decimal GoodsRefund { get; init; }

    public decimal DeliveryFeeRefund { get; init; }

    public decimal TotalCredit { get; init; }

    public string? DeliveryRefundReason { get; init; }

    public string Reason { get; init; } = string.Empty;

    public ICollection<SaleReturnLine> Lines { get; } = [];
}
