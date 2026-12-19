using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Customers;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

internal static class ShippingSaleCorrection
{
    internal static async Task<bool> HasMatchingAssignmentAsync(IAppDbContext db, ShippingOrder order, CancellationToken token)
    {
        var assignment = await db.ShippingCustomerEffects.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == order.BranchId && row.ShippingOrderId == order.Id && row.Kind == ShippingCustomerEffectKind.CodAssigned, token);
        return (assignment?.SignedAmount ?? 0m) == -order.CodExpected;
    }

    internal static async Task CancelAsync(IAppDbContext db, CustomerLedgerWriter ledger, IActivityLogger activity,
        ShippingOrder order, CustomerBranchBalance? balance, DateTime at, int actor, string reason, CancellationToken token)
    {
        var from = order.Status;
        order.Status = ShippingLifecycle.Transition(from, ShippingAction.Cancel);
        order.LastEventAtUtc = at;
        var source = new ShippingEvent
        {
            BranchId = order.BranchId, ShippingOrderId = order.Id, EventType = ShippingEventKind.Cancelled,
            FromStatus = from, ToStatus = order.Status, EventKey = "cancelled", OccurredAtUtc = at,
            Reason = reason, ActorId = actor,
        };
        db.ShippingEvents.Add(source);
        await db.SaveChangesAsync(token);
        if (order.CodExpected > 0m)
        {
            ArgumentNullException.ThrowIfNull(balance);
            var effect = new ShippingCustomerEffect
            {
                BranchId = order.BranchId, CustomerId = order.CustomerId, ShippingOrderId = order.Id, EventId = source.Id,
                Kind = ShippingCustomerEffectKind.CodReleased, SignedAmount = order.CodExpected, CreatedAtUtc = at, CreatedById = actor,
            };
            db.ShippingCustomerEffects.Add(effect);
            ledger.AppendShippingEffect(balance, effect);
        }

        activity.Add(new ActivityEntry(ActivityActions.ShippingOrderCancelled, ActivityEntityTypes.ShippingOrder,
            order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor, order.BranchId),
            NewValues = new { order.SaleInvoiceId, order.Status, CodReleased = order.CodExpected },
        });
        await db.SaveChangesAsync(token);
    }
}
