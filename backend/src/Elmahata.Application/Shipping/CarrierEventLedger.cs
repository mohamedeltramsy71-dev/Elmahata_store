using Elmahata.Application.Abstractions;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

/// <summary>Posts event-sourced carrier entries inside the caller's transaction.</summary>
public sealed class CarrierEventLedger(IAppDbContext db, IShippingRowLocks locks)
{
    internal async Task PostAsync(ShippingOrder order, ShippingEvent source, CancellationToken token,
        params (CarrierEntryKind Kind, decimal Amount)[] lines)
    {
        if (lines.All(line => line.Amount == 0m))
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

        foreach (var (kind, amount) in lines.Where(line => line.Amount != 0m))
        {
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
}
