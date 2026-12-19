using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.Shipping;

public enum ShippingSettlementFilter { Unposted = 1, Outstanding, Settled }

public sealed class ShippingReportQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CompanyId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? GovernorateId { get; init; }

    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }

    [EnumDataType(typeof(ShippingStatus), ErrorMessage = ValidationMessages.EnumValue)]
    public ShippingStatus? Status { get; init; }

    [EnumDataType(typeof(ShippingSettlementFilter), ErrorMessage = ValidationMessages.EnumValue)]
    public ShippingSettlementFilter? Settlement { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class ShippingReportRow
{
    public long Id { get; init; }
    public string Number { get; init; } = string.Empty;
    public int CompanyId { get; init; }
    public string CompanyName { get; init; } = string.Empty;
    public string Governorate { get; init; } = string.Empty;
    public string? InvoiceNumber { get; init; }
    public string? TrackingNo { get; init; }
    public ShippingStatus Status { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public decimal PaidAtDispatch { get; init; }
    public decimal CodExpected { get; init; }
    public decimal? CodCollected { get; init; }
    public decimal CarrierFees { get; init; }
    public decimal SettlementAdjustment { get; init; }
    public decimal OpenBalance { get; init; }
    public int LedgerEntries { get; init; }
    public DateTime? RefusedAtUtc { get; init; }
}

public sealed record ShippingOrderDetails(ShippingReportRow Order, SaleShipment Shipment, string RecipientName,
    string RecipientPhone, string City, string Address, string? PostalCode, long? SaleInvoiceId, Guid? WebOrderKey);

public sealed record ShippingCompanyReport(int CompanyId, string CompanyName, int Shipments, int InTransit,
    int DeliveredOutstanding, int AwaitingReturn, int Inspecting, decimal PaidAtDispatch, decimal CodExpected,
    decimal CodCollected, decimal CarrierFees, decimal RefusalFees, decimal SettlementAdjustment, decimal OpenBalance);

public sealed record ShippingReport(int BranchId, DateOnly? FromDate, DateOnly? ToDate, int? CompanyId, int? GovernorateId,
    ShippingStatus? Status, ShippingSettlementFilter? Settlement, IReadOnlyList<ShippingCompanyReport> Companies,
    PagedResult<ShippingReportRow> Shipments);
