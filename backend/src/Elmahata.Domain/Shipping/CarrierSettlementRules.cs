using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Shipping;

/// <summary>One signed allocation against a shipment's current carrier balance.</summary>
public sealed record CarrierAllocationRequest(long ShippingOrderId, decimal OpenBalance, decimal AppliedAmount);

/// <summary>A recorded allocation and the current locked shipment balance used for its reversal.</summary>
public sealed record CarrierReversalLine(long OriginalAllocationId, long ShippingOrderId,
    decimal OriginalAppliedAmount, decimal OpenBalance, bool HasConflictingLaterSettlement = false);

public sealed record CarrierAllocation(long ShippingOrderId, decimal AppliedAmount, decimal BalanceAfter,
    long? OriginalAllocationId = null)
{
    public decimal CarrierLedgerAmount => -AppliedAmount;
}

public sealed class CarrierSettlementPlan
{
    internal CarrierSettlementPlan(List<CarrierAllocation> allocations)
    {
        if (allocations.Count == 0)
        {
            throw new ArgumentException("A settlement requires at least one allocation.", nameof(allocations));
        }

        Allocations = allocations.AsReadOnly();
        NetAmount = SalesMoney.Balance(allocations.Sum(line => line.AppliedAmount), nameof(NetAmount));
    }

    public IReadOnlyList<CarrierAllocation> Allocations { get; }
    public decimal NetAmount { get; }
    public bool MovesMoney => NetAmount != 0m;
}

public static class CarrierSettlementRules
{
    /// <summary>Plans a single carrier and branch settlement from balances read under lock.</summary>
    public static CarrierSettlementPlan Allocate(IEnumerable<CarrierAllocationRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var shipments = new HashSet<long>();
        var allocations = new List<CarrierAllocation>();

        foreach (var request in requests)
        {
            AddShipment(shipments, request.ShippingOrderId);
            var balance = SalesMoney.Balance(request.OpenBalance, nameof(request.OpenBalance));
            var amount = SalesMoney.Balance(request.AppliedAmount, nameof(request.AppliedAmount));
            if (amount == 0m || Math.Sign(amount) != Math.Sign(balance) || Math.Abs(amount) > Math.Abs(balance))
            {
                throw new InvalidOperationException("The allocation must reduce the open balance of its shipment.");
            }

            allocations.Add(new CarrierAllocation(request.ShippingOrderId, amount, balance - amount));
        }

        return new CarrierSettlementPlan(allocations);
    }

    /// <summary>Reverses every allocation from one original settlement using current locked balances.</summary>
    public static CarrierSettlementPlan Reverse(IEnumerable<CarrierReversalLine> originalLines,
        decimal? availableAccountBalance = null, bool alreadyReversed = false, bool originalIsReversal = false)
    {
        ArgumentNullException.ThrowIfNull(originalLines);
        if (alreadyReversed || originalIsReversal)
        {
            throw new InvalidOperationException("Only an unreversed original settlement can be reversed.");
        }

        var shipments = new HashSet<long>();
        var originalIds = new HashSet<long>();
        var allocations = new List<CarrierAllocation>();
        foreach (var line in originalLines)
        {
            AddShipment(shipments, line.ShippingOrderId);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line.OriginalAllocationId);
            if (!originalIds.Add(line.OriginalAllocationId))
            {
                throw new ArgumentException("The same original allocation cannot be reversed twice.", nameof(originalLines));
            }

            if (line.HasConflictingLaterSettlement)
            {
                throw new InvalidOperationException("A later settlement conflicts with the reversal.");
            }

            var amount = SalesMoney.Balance(line.OriginalAppliedAmount, nameof(line.OriginalAppliedAmount));
            ArgumentOutOfRangeException.ThrowIfZero(amount);
            var balance = SalesMoney.Balance(line.OpenBalance, nameof(line.OpenBalance));
            var balanceAfter = SalesMoney.Balance(balance + amount, nameof(CarrierAllocation.BalanceAfter));
            allocations.Add(new CarrierAllocation(line.ShippingOrderId, -amount, balanceAfter, line.OriginalAllocationId));
        }

        var plan = new CarrierSettlementPlan(allocations);
        if (availableAccountBalance is decimal available)
        {
            SalesMoney.Amount(available, nameof(availableAccountBalance));
        }

        if (plan.NetAmount < 0m && (availableAccountBalance ?? 0m) < -plan.NetAmount)
        {
            throw new InvalidOperationException("The posting account cannot fund the settlement reversal.");
        }

        return plan;
    }

    private static void AddShipment(HashSet<long> shipments, long shippingOrderId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shippingOrderId);
        if (!shipments.Add(shippingOrderId))
        {
            throw new ArgumentException("A settlement can allocate to a shipment only once.", nameof(shippingOrderId));
        }
    }
}
