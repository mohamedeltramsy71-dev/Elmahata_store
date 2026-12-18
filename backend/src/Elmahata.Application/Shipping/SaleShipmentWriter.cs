using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Customers;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed record SaleShipment(long Id, string Number, ShippingStatus Status,
    decimal PaidAtDispatch, decimal CreditOffset, decimal CodExpected,
    string? TrackingNo = null, DateTime? DispatchedAtUtc = null, DateTime? DeliveredAtUtc = null, decimal? CodCollected = null, DateTime? RefusedAtUtc = null, DateTime? ReturnedAtUtc = null)
{
    internal static SaleShipment FromOrder(ShippingOrder order) =>
        new(order.Id, order.Number, order.Status, order.PaidAtDispatch, order.CreditOffset,
            order.CodExpected, order.TrackingNo, order.DispatchedAtUtc, order.DeliveredAtUtc, order.CodCollected, order.RefusedAtUtc, order.ReturnedAtUtc);
}

/// <summary>Creates the shipment and delegates COD inside the caller's sale transaction.</summary>
public sealed class SaleShipmentWriter(IAppDbContext db, CustomerLedgerWriter ledger, IActivityLogger activity, IClock clock)
{
    internal async Task<SaleShipment> CreateAsync(SaleInvoice invoice, ShippingQuote quote, string number,
        CustomerBranchBalance? balance, CancellationToken token)
    {
        var amounts = new ShippingAmounts(invoice.GoodsNet, invoice.DeliveryFee, invoice.PaidAtPosting,
            invoice.UsedAccountCreditAtPosting + invoice.ExchangeOffsetAtPosting);
        var at = clock.UtcNow;
        if (balance is not null && balance.UpdatedAtUtc > at)
        {
            at = balance.UpdatedAtUtc;
        }

        var order = new ShippingOrder
        {
            BranchId = invoice.BranchId,
            Number = number,
            SourceKind = ShippingSourceKind.Cashier,
            SaleInvoiceId = invoice.Id,
            CustomerId = invoice.CustomerId ?? throw new InvalidOperationException("A shipment requires a customer."),
            CompanyId = quote.CompanyId,
            RateId = quote.RateId,
            GovernorateId = quote.GovernorateId,
            Status = ShippingLifecycle.Transition(ShippingStatus.None, ShippingAction.Create),
            CreatedAtUtc = at,
            CreatedById = invoice.PostedById,
            CompanyNameSnapshot = quote.CompanyName,
            GovernorateSnapshot = quote.GovernorateName,
            City = invoice.City!,
            Address = invoice.Address!,
            PostalCode = invoice.PostalCode,
            RecipientName = invoice.RecipientName!,
            RecipientPhone = invoice.RecipientPhone!,
            GoodsNet = amounts.GoodsNet,
            DeliveryFee = amounts.DeliveryFee,
            Total = amounts.Total,
            PaidAtDispatch = amounts.PaidAtDispatch,
            CreditOffset = amounts.CreditOffset,
            CodExpected = amounts.CodExpected,
            LastEventAtUtc = at,
        };
        db.ShippingOrders.Add(order);
        await db.SaveChangesAsync(token);

        var created = new ShippingEvent
        {
            BranchId = order.BranchId,
            ShippingOrderId = order.Id,
            EventType = ShippingEventKind.Created,
            FromStatus = ShippingStatus.None,
            ToStatus = order.Status,
            OccurredAtUtc = at,
            ActorId = invoice.PostedById,
            EventKey = "sale-posted",
        };
        db.ShippingEvents.Add(created);
        await db.SaveChangesAsync(token);

        if (amounts.CodExpected > 0m)
        {
            var effect = new ShippingCustomerEffect
            {
                BranchId = order.BranchId,
                CustomerId = order.CustomerId,
                ShippingOrderId = order.Id,
                EventId = created.Id,
                Kind = ShippingCustomerEffectKind.CodAssigned,
                SignedAmount = amounts.CustomerCodAssignment,
                CreatedAtUtc = at,
                CreatedById = invoice.PostedById,
            };
            db.ShippingCustomerEffects.Add(effect);
            ledger.AppendShippingEffect(balance ?? throw new InvalidOperationException("COD requires a customer balance."), effect);
        }

        activity.Add(new ActivityEntry(ActivityActions.ShippingOrderCreated, ActivityEntityTypes.ShippingOrder,
            order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(order.CreatedById, order.BranchId),
            NewValues = new { order.Number, order.SaleInvoiceId, order.RateId, order.PaidAtDispatch, order.CreditOffset, order.CodExpected },
        });
        await db.SaveChangesAsync(token);
        return SaleShipment.FromOrder(order);
    }

    internal Task<SaleShipment?> ReadAsync(SaleInvoice invoice, CancellationToken token) =>
        db.ShippingOrders.AsNoTracking()
            .Where(order => order.BranchId == invoice.BranchId && order.SaleInvoiceId == invoice.Id)
            .Select(order => new SaleShipment(order.Id, order.Number, order.Status,
                order.PaidAtDispatch, order.CreditOffset, order.CodExpected, order.TrackingNo, order.DispatchedAtUtc, order.DeliveredAtUtc, order.CodCollected, order.RefusedAtUtc, order.ReturnedAtUtc))
            .SingleOrDefaultAsync(token);
}
