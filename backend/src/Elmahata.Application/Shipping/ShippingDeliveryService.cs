using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class ConfirmShippingDeliveryRequest
{
    [Required(ErrorMessage = "أدخل المبلغ الذي حصّله المندوب.")]
    public decimal? CodCollected { get; init; }
}

public sealed class ShippingDeliveryService(IAppDbContext db, StockBranchResolver branches, IShippingRowLocks locks,
    ICurrentUser user, IClock clock, IActivityLogger activity)
{
    private static readonly Error NotFound = Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found");
    private static readonly Error Review = Error.Conflict(
        "المبلغ المحصّل يختلف عن المطلوب. سُجّلت ملاحظة مراجعة.", "shipping_cod_review_required");

    public async Task<Result<SaleShipment>> ConfirmAsync(long id, int? branchId, ConfirmShippingDeliveryRequest request,
        string? idempotencyFingerprint, CancellationToken token)
    {
        if (request.CodCollected is not decimal collected || collected < 0m ||
            collected > 9_999_999_999_999_999.99m || collected != Money.Round2(collected))
        {
            return Result<SaleShipment>.Failure(Error.Validation("أدخل مبلغ تحصيل صحيحًا بمنزلتين عشريتين على الأكثر."));
        }

        if (id <= 0)
        {
            return Result<SaleShipment>.Failure(NotFound);
        }

        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<SaleShipment>.Failure(branch.Error);
        }

        if (user.UserId is not int actorId)
        {
            return Result<SaleShipment>.Failure(Error.Unauthorized("يجب تسجيل الدخول."));
        }

        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.OrdersAsync(branch.Value, [id], token);
        var order = await db.ShippingOrders.SingleOrDefaultAsync(row => row.BranchId == branch.Value && row.Id == id, token);
        if (order is null)
        {
            return Result<SaleShipment>.Failure(NotFound);
        }

        var amountText = collected.ToString("F2", CultureInfo.InvariantCulture);
        bool needsReview = collected != order.CodExpected;
        var eventKey = idempotencyFingerprint is null
            ? needsReview ? $"delivery-review:{amountText}" : "delivery"
            : $"delivery:{idempotencyFingerprint}";
        var previous = await db.ShippingEvents.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == branch.Value && row.ShippingOrderId == id && row.EventKey == eventKey, token);
        if (previous is not null)
        {
            if (previous.ExternalReference != amountText)
            {
                return Result<SaleShipment>.Failure(Error.Conflict(
                    "مفتاح الطلب مستخدم مع مبلغ مختلف.", "shipping_delivery_key_conflict"));
            }

            return previous.EventType == ShippingEventKind.DeliveryReview
                ? Result<SaleShipment>.Failure(Review)
                : Result<SaleShipment>.Success(SaleShipment.FromOrder(order));
        }

        if (order.Status == ShippingStatus.Delivered && order.CodCollected == collected)
        {
            return Result<SaleShipment>.Success(SaleShipment.FromOrder(order));
        }

        if (order.Status != ShippingStatus.Dispatched)
        {
            return Result<SaleShipment>.Failure(Error.Conflict(
                "حالة الشحنة لا تسمح بتأكيد التسليم.", "shipping_delivery_unavailable"));
        }

        var at = clock.UtcNow;
        if (at < order.LastEventAtUtc)
        {
            at = order.LastEventAtUtc;
        }

        var shippingEvent = new ShippingEvent
        {
            BranchId = order.BranchId,
            ShippingOrderId = id,
            ActorId = actorId,
            OccurredAtUtc = at,
            EventKey = eventKey,
            ExternalReference = amountText,
            FromStatus = order.Status,
            ToStatus = order.Status,
            EventType = ShippingEventKind.DeliveryReview,
        };
        order.LastEventAtUtc = at;
        db.ShippingEvents.Add(shippingEvent);

        if (needsReview)
        {
            shippingEvent.Reason = $"COD reported {amountText}; expected {order.CodExpected.ToString("F2", CultureInfo.InvariantCulture)}.";
            RecordActivity(ActivityActions.ShippingDeliveryReviewed, order, actorId, new { Reported = collected, order.CodExpected });
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return Result<SaleShipment>.Failure(Review);
        }

        var amounts = new ShippingAmounts(order.GoodsNet, order.DeliveryFee, order.PaidAtDispatch, order.CreditOffset)
            .ConfirmDelivery(collected);
        order.Status = ShippingLifecycle.Transition(order.Status, ShippingAction.ConfirmDelivery);
        order.DeliveredAtUtc = at;
        order.CodCollected = amounts.CodCollected;
        shippingEvent.EventType = ShippingEventKind.Delivered;
        shippingEvent.ToStatus = order.Status;
        RecordActivity(ActivityActions.ShippingOrderDelivered, order, actorId,
            new { order.Number, order.Status, amounts.CodCollected, amounts.CarrierFee });
        await db.SaveChangesAsync(token);
        await PostCarrierEntriesAsync(order, shippingEvent, amounts, token);
        await tx.CommitAsync(token);
        return Result<SaleShipment>.Success(SaleShipment.FromOrder(order));
    }

    private async Task PostCarrierEntriesAsync(ShippingOrder order, ShippingEvent source, DeliveryAmounts amounts,
        CancellationToken token)
    {
        if (amounts.CodCollected == 0m && amounts.CarrierFee == 0m)
        {
            return;
        }

        await locks.CarrierBalanceAsync(order.CompanyId, order.BranchId, token);
        var balance = await db.CarrierBranchBalances.SingleOrDefaultAsync(row =>
            row.CompanyId == order.CompanyId && row.BranchId == order.BranchId, token);
        if (balance is null)
        {
            balance = new CarrierBranchBalance { CompanyId = order.CompanyId, BranchId = order.BranchId };
            db.CarrierBranchBalances.Add(balance);
        }

        await AppendAsync(CarrierEntryKind.CodCollected, amounts.CodCollected);
        await AppendAsync(CarrierEntryKind.OutboundFee, -amounts.CarrierFee);

        async Task AppendAsync(CarrierEntryKind kind, decimal amount)
        {
            if (amount == 0m)
            {
                return;
            }

            balance.Balance += amount;
            if (balance.UpdatedAtUtc < source.OccurredAtUtc)
            {
                balance.UpdatedAtUtc = source.OccurredAtUtc;
            }

            db.CarrierEntries.Add(new CarrierEntry
            {
                BranchId = order.BranchId,
                CompanyId = order.CompanyId,
                ShippingOrderId = order.Id,
                ShippingEventId = source.Id,
                Kind = kind,
                SignedAmount = amount,
                BalanceAfter = balance.Balance,
                OccurredAtUtc = source.OccurredAtUtc,
                ActorId = source.ActorId,
            });
            // Persist each row in the same order as the running balance.
            await db.SaveChangesAsync(token);
        }
    }

    private void RecordActivity(string action, ShippingOrder order, int actorId, object values) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.ShippingOrder, order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actorId, order.BranchId),
            NewValues = values,
        });
}
