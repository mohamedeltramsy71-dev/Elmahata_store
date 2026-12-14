using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Shipping;

public enum RefusalLossBearer : byte
{
    Store = 1,
    Customer,
}

public sealed record DeliveryAmounts(decimal CodCollected, decimal CarrierFee)
{
    public decimal CarrierBalance => CodCollected - CarrierFee;
}

public sealed record RefusalCosts
{
    public RefusalCosts(decimal outboundActual, decimal returnActual)
    {
        OutboundActual = SalesMoney.Amount(outboundActual, nameof(outboundActual));
        ReturnActual = SalesMoney.Amount(returnActual, nameof(returnActual));
        Total = SalesMoney.Amount(OutboundActual + ReturnActual, nameof(Total));
    }

    public decimal OutboundActual { get; }
    public decimal ReturnActual { get; }
    public decimal Total { get; }

    public decimal CarrierOutboundEntry => -OutboundActual;
    public decimal CarrierReturnEntry => -ReturnActual;
}

public sealed record RefusalCorrection(
    decimal CodReleased, decimal GoodsRefund, decimal DeliveryFeeRefund, decimal CustomerRefusalCharge)
{
    public decimal CustomerLedgerEffect => CodReleased - GoodsRefund - DeliveryFeeRefund + CustomerRefusalCharge;
}

/// <summary>Immutable payment instructions and the amounts derived from the delivery or return.</summary>
public sealed class ShippingAmounts
{
    public ShippingAmounts(decimal goodsNet, decimal deliveryFee, decimal paidAtDispatch, decimal creditOffset = 0m)
    {
        GoodsNet = SalesMoney.Amount(goodsNet, nameof(goodsNet));
        DeliveryFee = SalesMoney.Amount(deliveryFee, nameof(deliveryFee));
        PaidAtDispatch = SalesMoney.Amount(paidAtDispatch, nameof(paidAtDispatch));
        CreditOffset = SalesMoney.Amount(creditOffset, nameof(creditOffset));
        Total = SalesMoney.Amount(GoodsNet + DeliveryFee, nameof(Total));

        CodExpected = Total - PaidAtDispatch - CreditOffset;
        if (CodExpected < 0m)
        {
            throw new InvalidOperationException("Payment and applied credit exceed the shipping invoice total.");
        }
    }

    public decimal GoodsNet { get; }
    public decimal DeliveryFee { get; }
    public decimal PaidAtDispatch { get; }
    public decimal CreditOffset { get; }
    public decimal Total { get; }
    public decimal CodExpected { get; }

    public decimal CustomerCodAssignment => -CodExpected;

    public DeliveryAmounts ConfirmDelivery(decimal codCollected)
    {
        SalesMoney.Amount(codCollected, nameof(codCollected));
        if (codCollected != CodExpected)
        {
            throw new InvalidOperationException("Collected COD must match the shipment instructions.");
        }

        return new DeliveryAmounts(codCollected, DeliveryFee);
    }

    public RefusalCorrection CorrectRefusal(RefusalCosts costs, RefusalLossBearer lossBearer)
    {
        ArgumentNullException.ThrowIfNull(costs);
        var customerCharge = lossBearer switch
        {
            RefusalLossBearer.Store => 0m,
            RefusalLossBearer.Customer => costs.Total,
            _ => throw new ArgumentOutOfRangeException(nameof(lossBearer)),
        };

        return new RefusalCorrection(CodExpected, GoodsNet, DeliveryFee, customerCharge);
    }
}
