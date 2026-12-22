using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.Shipping;

public sealed class CarrierStatementQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int ShipmentPage { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int ShipmentPageSize { get; init; } = 20;

    public bool OnlyOutstanding { get; init; }
}

public sealed record CarrierStatementEntry(long Id, long ShippingOrderId, string ShippingNumber, CarrierEntryKind Kind,
    decimal SignedAmount, decimal BalanceAfter, DateTime OccurredAtUtc, int ActorId, long? ShippingEventId,
    long? AllocationId, long? SettlementId, long? ReversalOfId, string? Reason);

public sealed record CarrierShipmentBalance(long ShippingOrderId, string ShippingNumber, long? SaleInvoiceId,
    string? SaleInvoiceNumber, Guid? WebOrderKey, ShippingStatus Status, decimal CodExpected, decimal? CodCollected,
    decimal OpenBalance, string? WebOrderNumber = null);

public sealed record CarrierStatementTotals(decimal OpeningBalance, decimal ClosingBalance, decimal CurrentBalance,
    decimal CodCollected, decimal OutboundFees, decimal ReturnFees, decimal SettlementAdjustment,
    decimal CashReceived, decimal CashPaid, int OffsetCount);

public sealed record CarrierStatement(int CompanyId, string CompanyName, bool IsActive, int BranchId,
    DateOnly? FromDate, DateOnly? ToDate, CarrierStatementTotals Totals, PagedResult<CarrierStatementEntry> Entries,
    PagedResult<CarrierShipmentBalance> Shipments);
