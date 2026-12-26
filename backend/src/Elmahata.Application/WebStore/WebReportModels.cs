using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.WebStore;

public class WebReportQuery
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public FinancePeriod? Period { get; init; }
    public DateOnly? PeriodDate { get; init; }
}

public sealed class WebReportPageQuery : WebReportQuery
{
    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed record WebDashboardSummary(int PendingOrders, int ExpiringOrders, int AwaitingApproval, int PendingProofs,
    int ReturnsForInspection, int OpenRefunds, int UnresolvedRefusals);

public sealed record WebGoodsActivity(long Units, decimal GoodsAmount, decimal KnownCost, long UnknownCostUnits);
public sealed record WebInventoryPosition(int Orders, long Units, decimal KnownCost, long UnknownCostUnits);
public sealed record WebRefundActivity(decimal DuesRaised, decimal Payments, decimal AppliedToRefusals, decimal OutstandingAtClose);
public sealed record WebStoreReport(int BranchId, DateTime FromUtc, DateTime ToUtcExclusive, WebTradingActivity Trading,
    WebInventoryPosition Staged, WebInventoryPosition InTransit, decimal WalletReceipts, WebRefundActivity Refunds);

public sealed record WebTradingActivity(WebGoodsActivity Delivered, WebGoodsActivity Returned, decimal DeliveryFees,
    decimal DeliveryRefunds, decimal RecoveredRefusalCharges, decimal CarrierCosts, decimal CodConfirmed)
{
    public decimal NetGoodsSales => Delivered.GoodsAmount - Returned.GoodsAmount;
    public decimal KnownNetCost => Delivered.KnownCost - Returned.KnownCost;
    public bool HasUnknownCost => Delivered.UnknownCostUnits > 0 || Returned.UnknownCostUnits > 0;
    public decimal NetDeliveryRevenue => DeliveryFees - DeliveryRefunds + RecoveredRefusalCharges;
    public decimal? Contribution => HasUnknownCost ? null : NetGoodsSales + NetDeliveryRevenue - KnownNetCost - CarrierCosts;
}

public sealed record WebShipmentMovement(string OrderNumber, string ShipmentNumber, ShippingStatus CurrentStatus,
    DateTime ExecutedAtUtc, DateTime? DispatchedAtUtc, DateTime? DeliveredAtUtc, DateTime? RefusedAtUtc,
    DateTime? ReturnedAtUtc, DateTime? CancelledAtUtc, decimal GoodsNet, decimal DeliveryFee, decimal? CodCollected);

public sealed record WebReturnMovement(long Id, string OrderNumber, string ShipmentNumber, DateTime ApprovedAtUtc,
    decimal GoodsRefund, decimal DeliveryFeeRefund, long Units, decimal KnownRestoredCost, long UnknownCostUnits);
