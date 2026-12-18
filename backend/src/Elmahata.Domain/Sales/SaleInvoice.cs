using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;

namespace Elmahata.Domain.Sales;

/// <summary>A posted sale with the prices, customer identity and settlement captured at posting.</summary>
public class SaleInvoice : AuditableEntity, IBranchOwned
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

    public int? CustomerId { get; init; }

    public Customer? Customer { get; init; }

    public string? CustomerNameSnapshot { get; init; }

    public string? CustomerPhoneSnapshot { get; init; }

    public SaleInvoiceStatus Status { get; set; } = SaleInvoiceStatus.Posted;

    public decimal GrossGoods { get; init; }

    public decimal LineDiscountTotal { get; init; }

    public decimal InvoiceDiscountTotal { get; init; }

    public decimal GoodsNet { get; init; }

    public decimal DeliveryFee { get; init; }

    public decimal Total { get; init; }

    public decimal PaidAtPosting { get; init; }

    public decimal ExchangeOffsetAtPosting { get; init; }

    public decimal DueAtPosting { get; init; }

    public decimal UsedAccountCreditAtPosting { get; init; }

    public SaleDiscountSource? DiscountSource { get; init; }

    public SaleDiscountMode? DiscountMode { get; init; }

    public decimal? DiscountInput { get; init; }

    public string? DiscountReason { get; init; }

    public long? ShippingRateId { get; init; }
    public bool IsDelivery { get; init; }

    public string? RecipientName { get; init; }

    public string? RecipientPhone { get; init; }

    public string? Governorate { get; init; }

    public string? City { get; init; }

    public string? Address { get; init; }

    public string? PostalCode { get; init; }

    public string? Notes { get; init; }

    public ICollection<SaleInvoiceLine> Lines { get; } = [];
}
