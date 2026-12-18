using Elmahata.Application.Shipping;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public sealed record PostedSale(
    long Id,
    string Number,
    int BranchId,
    long ShiftId,
    int? CustomerId,
    DateTime PostedAtUtc,
    SaleInvoiceStatus Status,
    decimal GoodsNet,
    decimal DeliveryFee,
    decimal Total,
    decimal Paid,
    decimal Due,
    decimal UsedAccountCredit,
    IReadOnlyList<PostedSalePayment> Payments,
    long? ShippingRateId = null,
    SaleShipment? Shipment = null);

public sealed record PostedSalePayment(
    long Id, string Number, int PaymentMethodId, string PaymentMethodName, PaymentMethodKind Kind, decimal Amount);

public sealed record ChangedSalePricing(string Code, string Message, SalePricing Pricing, IReadOnlyList<SalePriceLine> Lines,
    string QuoteFingerprint, IReadOnlyList<SalePromotionLine> Promotions, ShippingQuote? Shipping = null);

public sealed record SalePostingResult(PostedSale? Sale, ChangedSalePricing? PriceChange, ExchangeDetails? Exchange = null)
{
    internal static SalePostingResult Created(PostedSale sale, ExchangeDetails? exchange = null) => new(sale, null, exchange);

    internal static SalePostingResult Reprice(CashierQuote quote, ShippingQuote? shipping) =>
        new(null, new ChangedSalePricing(
            "sale_price_changed", "اتغير تسعير الفاتورة. راجع الأسعار الجديدة وأكّدها.", quote.Pricing, quote.Prices, quote.Fingerprint, quote.Promotions, shipping));
}
