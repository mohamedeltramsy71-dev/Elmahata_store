using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebOrderLifecycle(IAppDbContext db, IClock clock, ICurrentUser staff, WebBranchScope scope,
    WebRequestReplay replay, WebOrderBenefits benefits, WebOrderRepricing repricing, WebOrderPayments payments)
{
    public const int ExpiryBatchSize = 100;

    private static readonly Error Missing = Error.NotFound("طلب المتجر غير متاح.", "web_order_not_found");
    private static readonly Error Closed = Error.Conflict("حالة الطلب الحالية لا تسمح بالإجراء.", "web_order_state_conflict");

    public async Task<Result<WebOrderChange>> CancelAsync(WebStoreAccess owner, Guid id, string key, CancellationToken token)
    {
        var written = await replay.ExecuteAsync(owner, $"cancel-order/{id:N}", key, id.ToByteArray(), async () =>
        {
            var order = await OwnedAsync(owner, id, token);
            if (order is null) return Result<WebRequestResult>.Failure(Missing);
            var closed = await CloseAsync(order, WebOrderStatus.Cancelled, (WebOrderActorKind)owner.PrincipalKind, null, token);
            return closed.IsSuccess ? Result<WebRequestResult>.Success(new(order.Id, 200)) : Result<WebRequestResult>.Failure(closed.Error);
        }, token);
        return await ReadReplayAsync(owner, id, written, token);
    }

    public async Task<Result<WebOrderChange>> AcceptAsync(WebStoreAccess owner, Guid id, Guid quoteId, string key, CancellationToken token)
    {
        var written = await replay.ExecuteAsync(owner, $"accept-order/{id:N}", key, quoteId.ToByteArray(), async () =>
        {
            var order = await OwnedAsync(owner, id, token);
            if (order is null) return Result<WebRequestResult>.Failure(Missing);
            if (order.Status != WebOrderStatus.AwaitingApproval || order.ExpiresAtUtc <= clock.UtcNow || order.PendingQuoteId != quoteId)
                return Result<WebRequestResult>.Failure(Closed);

            await ClaimAsync(order, token);
            var accepted = await repricing.AcceptAsync(order, quoteId, token);
            if (accepted.IsFailure) return Result<WebRequestResult>.Failure(accepted.Error);
            order.PendingQuoteId = null;
            var source = Move(order, WebOrderStatus.PendingReview, (WebOrderActorKind)owner.PrincipalKind, accepted.Value, null);
            await db.SaveChangesAsync(token);
            var paid = await payments.ReadAsync(order.BranchId, order.Id, token);
            var total = await (from attempt in db.WebOrderAttempts.AsNoTracking()
                               join document in db.PriceDocuments.IgnoreQueryFilters().AsNoTracking() on attempt.PriceDocumentId equals document.Id
                               where attempt.Id == accepted.Value && attempt.BranchId == order.BranchId
                               select document.Total).SingleAsync(token);
            payments.AddDue(order, source, paid.Applied - total, WebRefundDueReason.PriceReduced);
            await db.SaveChangesAsync(token);
            return Result<WebRequestResult>.Success(new(order.Id, 200));
        }, token, consistentReads: true);
        return await ReadReplayAsync(owner, id, written, token);
    }

    public async Task<Result<WebOrderChange>> RejectAsync(int branch, long id, string reason, CancellationToken token)
    {
        var order = await StaffOrderAsync(branch, id, token);
        if (order is null) return Result<WebOrderChange>.Failure(Missing);
        var closed = await CloseAsync(order, WebOrderStatus.Rejected, WebOrderActorKind.Staff, reason.Trim(), token);
        return closed.IsSuccess ? Result<WebOrderChange>.Success(Details(order)) : Result<WebOrderChange>.Failure(closed.Error);
    }

    public async Task<Result<WebCheckoutDetails>> RequoteAsync(int branch, long id, WebOrderRequoteRequest request, CancellationToken token)
    {
        var order = await StaffOrderAsync(branch, id, token);
        if (order is null) return Result<WebCheckoutDetails>.Failure(Missing);
        if (!Live(order.Status) || order.ExpiresAtUtc <= clock.UtcNow) return Result<WebCheckoutDetails>.Failure(Closed);

        await ClaimAsync(order, token);
        var latest = await db.WebOrderAttempts.Where(row => row.BranchId == branch && row.OrderId == id)
            .OrderByDescending(row => row.AttemptNo).FirstAsync(token);
        if (latest.IsCurrent)
        {
            var released = await benefits.ReleaseBenefitsAsync(Key(order, latest), token);
            if (released.IsFailure) return Result<WebCheckoutDetails>.Failure(released.Error);
            latest.IsCurrent = false;
        }

        var proposed = await repricing.ProposeAsync(order, latest, request, token);
        if (proposed.IsFailure) return proposed;

        order.PendingQuoteId = proposed.Value.Id;
        Move(order, WebOrderStatus.AwaitingApproval, WebOrderActorKind.Staff, latest.Id, null);
        await db.SaveChangesAsync(token);
        return proposed;
    }

    public async Task<IReadOnlyList<WebOrderReviewItem>> ReviewAsync(int branch, long? after, CancellationToken token)
    {
        if (scope.BranchId != branch || staff.UserId is null) throw new InvalidOperationException("Order review requires a staff branch.");
        return await db.WebOrders.AsNoTracking().Where(row => row.BranchId == branch && row.Id > (after ?? 0) &&
            (row.Status == WebOrderStatus.PendingReview || row.Status == WebOrderStatus.AwaitingApproval))
            .OrderBy(row => row.Id).Take(100)
            .Select(row => new WebOrderReviewItem(row.Id, row.PublicId, row.Number, row.Status, row.ExpiresAtUtc)).ToListAsync(token);
    }

    public async Task<Result<WebOrderAdminDetails>> AdminDetailsAsync(int branch, long id, CancellationToken token)
    {
        if (scope.BranchId != branch || staff.UserId is null)
            throw new InvalidOperationException("Order details require a staff branch.");

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var order = await db.WebOrders.AsNoTracking().Where(row => row.BranchId == branch && row.Id == id)
            .Select(row => new { row.Id, row.PublicId, row.Number, row.Status, row.SubmittedAtUtc,
                row.ExpiresAtUtc, row.PendingQuoteId }).SingleOrDefaultAsync(token);
        if (order is null) return Result<WebOrderAdminDetails>.Failure(Missing);

        var attempt = await db.WebOrderAttempts.AsNoTracking()
            .Where(row => row.BranchId == branch && row.OrderId == id)
            .OrderByDescending(row => row.AttemptNo)
            .Select(row => new { row.Id, row.AttemptNo, row.IsCurrent, row.AcceptedAtUtc, row.PriceDocumentId, row.Snapshot })
            .FirstAsync(token);

        var snapshot = JsonSerializer.Deserialize<WebCheckoutDetails>(attempt.Snapshot)!;
        var lines = await (from line in db.WebOrderLineSnapshots.AsNoTracking()
                           join price in db.PriceLines.IgnoreQueryFilters().AsNoTracking() on line.PriceLineId equals price.Id
                           where line.BranchId == branch && line.AttemptId == attempt.Id && price.PriceDocumentId == attempt.PriceDocumentId
                           orderby price.LineNo
                           select new WebOrderAdminLine(price.Id, line.ListingVariantId, line.ProductName, line.VariantLabel,
                               line.Sku, price.Quantity, price.ChargedUnitPrice, price.NetAmount)).ToArrayAsync(token);
        var reservation = await db.WebBenefitReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.PriceDocumentId == attempt.PriceDocumentId && row.Document.BranchId == branch)
            .Select(row => new { row.Status, row.ExpiresAtUtc }).SingleOrDefaultAsync(token);

        var shipment = await (from fulfillment in db.WebFulfillments.AsNoTracking()
                              join parcel in db.ShippingOrders.AsNoTracking() on fulfillment.ShippingOrderId equals parcel.Id
                              where fulfillment.BranchId == branch && fulfillment.OrderId == id && parcel.BranchId == branch
                              select new WebOrderAdminShipment(parcel.Id, parcel.Number, parcel.Status, parcel.TrackingNo,
                                  parcel.DispatchedAtUtc, parcel.DeliveredAtUtc, parcel.PaidAtDispatch, parcel.CodExpected))
            .SingleOrDefaultAsync(token);
        var paid = await payments.ReadAsync(branch, id, token);
        var pendingProof = await db.WebPaymentProofs.AsNoTracking().AnyAsync(row =>
            row.BranchId == branch && row.OrderId == id && row.Status == WebPaymentProofStatus.Pending, token);

        await transaction.CommitAsync(token);
        return Result<WebOrderAdminDetails>.Success(new(order.Id, order.PublicId, branch, order.Number, order.Status,
            order.SubmittedAtUtc, order.ExpiresAtUtc, order.PendingQuoteId is not null,
            new(attempt.AttemptNo, attempt.IsCurrent, attempt.AcceptedAtUtc, reservation?.Status, reservation?.ExpiresAtUtc),
            lines, snapshot.Shipping, snapshot.GoodsNet, snapshot.Total, paid, pendingProof, shipment));
    }

    public async Task<IReadOnlyList<WebOrderExpiry>> DueAsync(CancellationToken token)
    {
        var now = clock.UtcNow;
        return await db.WebOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(row => (row.Status == WebOrderStatus.PendingReview || row.Status == WebOrderStatus.AwaitingApproval)
                && row.ExpiresAtUtc <= now)
            .OrderBy(row => row.ExpiresAtUtc).ThenBy(row => row.Id).Take(ExpiryBatchSize)
            .Select(row => new WebOrderExpiry(row.BranchId, row.Id)).ToListAsync(token);
    }

    public async Task<Result> ExpireAsync(WebOrderExpiry item, CancellationToken token)
    {
        if (scope.BranchId != item.BranchId || scope.Access is not null)
            throw new InvalidOperationException("Order expiry requires a bound worker scope.");

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var order = await db.WebOrders.SingleOrDefaultAsync(row => row.BranchId == item.BranchId && row.Id == item.OrderId, token);
        if (order is null || !Live(order.Status) || order.ExpiresAtUtc > clock.UtcNow) return Result.Success();

        var closed = await CloseAsync(order, WebOrderStatus.Expired, WebOrderActorKind.Worker, null, token);
        if (closed.IsSuccess) await transaction.CommitAsync(token);
        return closed;
    }

    private async Task<Result> CloseAsync(WebOrder order, WebOrderStatus target, WebOrderActorKind actor, string? reason,
        CancellationToken token)
    {
        if (order.Status == target) return Result.Success();
        if (!Live(order.Status) || (target != WebOrderStatus.Expired && order.ExpiresAtUtc <= clock.UtcNow))
            return Result.Failure(Closed);

        await ClaimAsync(order, token);
        var current = await db.WebOrderAttempts.SingleOrDefaultAsync(row =>
            row.BranchId == order.BranchId && row.OrderId == order.Id && row.IsCurrent, token);
        if (current is not null)
        {
            var released = await benefits.ReleaseBenefitsAsync(Key(order, current), token);
            if (released.IsFailure) return Result.Failure(released.Error);
            current.IsCurrent = false;
        }

        order.PendingQuoteId = null;
        var source = Move(order, target, actor, current?.Id, reason);
        await db.SaveChangesAsync(token);
        var paid = await payments.ReadAsync(order.BranchId, order.Id, token);
        payments.AddDue(order, source, paid.Applied, WebRefundDueReason.OrderClosed);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private async Task ClaimAsync(WebOrder order, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Order transitions require a transaction.");
        // Check the row version and take the order write lock before its reservation can change.
        db.Entry(order).Property(row => row.Status).IsModified = true;
        await db.SaveChangesAsync(token);
    }

    private WebOrderEvent Move(WebOrder order, WebOrderStatus target, WebOrderActorKind actor, long? attempt, string? reason)
    {
        var entry = new WebOrderEvent
        {
            BranchId = order.BranchId, EventKey = Guid.NewGuid().ToString("N"), Kind = target.ToString(),
            FromStatus = order.Status, ToStatus = target, OccurredAtUtc = clock.UtcNow,
            ActorKind = actor, AccountId = actor == WebOrderActorKind.Customer ? order.AccountId : null,
            StaffId = actor == WebOrderActorKind.Staff ? staff.UserId : null, AttemptId = attempt, Reason = reason,
        };
        order.Events.Add(entry);
        order.Status = target;
        return entry;
    }

    private async Task<WebOrder?> OwnedAsync(WebStoreAccess owner, Guid id, CancellationToken token)
    {
        if (!ReferenceEquals(scope.Access, owner)) throw new InvalidOperationException("Order lifecycle requires a validated owner.");
        var order = await db.WebOrders.SingleOrDefaultAsync(row => row.BranchId == owner.BranchId && row.PublicId == id, token);
        return order is not null && owner.Owns(order.BranchId, order.AccountId, order.GuestSessionId) ? order : null;
    }

    private Task<WebOrder?> StaffOrderAsync(int branch, long id, CancellationToken token)
    {
        if (scope.BranchId != branch || staff.UserId is null) throw new InvalidOperationException("Order review requires a staff branch.");
        return db.WebOrders.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token);
    }

    private async Task<Result<WebOrderChange>> ReadReplayAsync(WebStoreAccess owner, Guid id, Result<WebRequestResult> result, CancellationToken token)
    {
        if (result.IsFailure) return Result<WebOrderChange>.Failure(result.Error);
        var order = await OwnedAsync(owner, id, token);
        return order is null ? Result<WebOrderChange>.Failure(Missing) : Result<WebOrderChange>.Success(Details(order));
    }

    private static bool Live(WebOrderStatus status) => status is WebOrderStatus.PendingReview or WebOrderStatus.AwaitingApproval;
    private static WebOrderChange Details(WebOrder order) => new(order.PublicId, order.Status, order.ExpiresAtUtc);
    private static WebBenefitKey Key(WebOrder order, WebOrderAttempt attempt) =>
        new(new(order.BranchId, order.AccountId), attempt.WebOrderKey);
}
