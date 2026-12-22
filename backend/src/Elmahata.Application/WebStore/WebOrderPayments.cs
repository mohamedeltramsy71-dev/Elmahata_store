using Elmahata.Application.Abstractions;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebOrderPayments(IAppDbContext db, IClock clock)
{
    internal async Task<WebOrderMoney> ReadAsync(int branch, long order, CancellationToken token)
    {
        return await db.WebOrders.AsNoTracking().Where(row => row.BranchId == branch && row.Id == order)
            .Select(row => new WebOrderMoney(
                db.WebReceipts.Where(receipt => receipt.BranchId == branch && receipt.OrderId == row.Id)
                    .Sum(receipt => (decimal?)receipt.Amount) ?? 0m,
                db.WebRefundDues.Where(due => due.BranchId == branch && due.OrderId == row.Id)
                    .Sum(due => (decimal?)due.DueAmount) ?? 0m,
                db.WebRefundDues.Where(due => due.BranchId == branch && due.OrderId == row.Id &&
                        due.ReasonKind == WebRefundDueReason.DeliveredReturn)
                    .Sum(due => (decimal?)due.DueAmount) ?? 0m)).SingleAsync(token);
    }

    public async Task<IReadOnlyList<WebRefundDueDetails>> ReviewAsync(int branch, long? afterId, CancellationToken token) =>
        await (from due in db.WebRefundDues.AsNoTracking()
               join order in db.WebOrders.AsNoTracking() on due.OrderId equals order.Id
               where due.BranchId == branch && order.BranchId == branch && due.Id > (afterId ?? 0)
               orderby due.Id
               select new WebRefundDueDetails(due.Id, order.PublicId, order.Number,
                   due.ReasonKind, due.DueAmount, due.CreatedAtUtc)).Take(100).ToListAsync(token);

    // Called with the order write lock held. Refunded or due money never funds COD.
    internal void AddDue(WebOrder order, WebOrderEvent source, decimal amount, WebRefundDueReason reason,
        long? correctionId = null)
    {
        if (amount <= 0m) return;
        db.WebRefundDues.Add(new WebRefundDue
        {
            BranchId = order.BranchId, OrderId = order.Id, SourceEventId = source.Id, ReasonKind = reason,
            CorrectionId = correctionId, DueAmount = amount, CreatedAtUtc = clock.UtcNow,
        });
    }
}

public sealed record WebOrderMoney(decimal Received, decimal RefundDue, decimal DeliveredRefundDue = 0m)
{
    public decimal Applied => Received - (RefundDue - DeliveredRefundDue);
}

public sealed record WebRefundDueDetails(long Id, Guid OrderId, string OrderNumber,
    WebRefundDueReason Reason, decimal Amount, DateTime CreatedAtUtc);
