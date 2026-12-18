using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed partial class CarrierSettlementService
{
    private static readonly Error InvalidReversal = Error.Conflict(
        "لا يمكن عكس السند بسبب تسوية لاحقة أو عكس سابق أو عدم تطابق القيود.",
        "carrier_settlement_reversal_unavailable");

    public async Task<Result<PostedCarrierSettlement>> ReverseAsync(long id, ReverseCarrierSettlementRequest request,
        CancellationToken token)
    {
        var reason = Clean(request.Reason);
        if (id <= 0 || request.ClientSettlementKey == Guid.Empty || reason is null || reason.Length > 300 || request.ShiftId is <= 0)
        {
            return Result<PostedCarrierSettlement>.Failure(Error.Validation("أدخل السند ومفتاح الطلب وسبب العكس."));
        }

        var branch = await branches.ResolveAsync(request.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<PostedCarrierSettlement>.Failure(branch.Error);
        }

        if (user.UserId is not int actorId)
        {
            return Result<PostedCarrierSettlement>.Failure(Error.Unauthorized("يجب تسجيل الدخول."));
        }

        int branchId = branch.Value;
        var source = await db.CarrierSettlements.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.BranchId == branchId, token);
        if (source is null)
        {
            return Result<PostedCarrierSettlement>.Failure(Error.NotFound("سند التسوية غير موجود.", "carrier_settlement_not_found"));
        }

        int companyId = source.CompanyId;
        var companyAllocations = db.CarrierAllocations.AsNoTracking()
            .Where(row => row.BranchId == branchId && row.CompanyId == companyId);
        var originals = await companyAllocations.Where(row => row.SettlementId == id)
            .OrderBy(row => row.ShippingOrderId).ToArrayAsync(token);
        long[] shipmentIds = originals.Select(row => row.ShippingOrderId).ToArray();
        await LockShipmentsAsync(branchId, companyId, shipmentIds, request.ShiftId, token);
        await locks.SettlementsAsync(branchId, [id], token);
        await locks.CarrierBalanceAsync(companyId, branchId, token);

        var existing = await db.CarrierSettlements.AsNoTracking().SingleOrDefaultAsync(
            row => row.BranchId == branchId && row.ClientSettlementKey == request.ClientSettlementKey, token);
        if (existing is not null)
        {
            var previousShift = existing.MoneyTransactionId is long reverseMoneyId
                ? await db.MoneyEntries.AsNoTracking().Where(row => row.BranchId == branchId && row.TransactionId == reverseMoneyId)
                    .Select(row => row.ShiftId).SingleAsync(token)
                : null;
            if (existing.ReversalOfId != id || existing.Reason != reason || previousShift != request.ShiftId)
            {
                return Result<PostedCarrierSettlement>.Failure(KeyConflict);
            }

            var previousLines = await companyAllocations.Where(row => row.SettlementId == existing.Id)
                .OrderBy(row => row.ShippingOrderId)
                .Select(row => new CarrierSettlementLine(row.ShippingOrderId, row.AppliedAmount)).ToArrayAsync(token);
            return Result<PostedCarrierSettlement>.Success(ToPosted(existing, previousLines));
        }

        if (originals.Length == 0 || originals.Sum(row => row.AppliedAmount) != source.NetAmount ||
            originals.Any(row => row.OriginalAllocationId is not null) || source.ReversalOfId is not null ||
            await db.CarrierSettlements.AnyAsync(row => row.BranchId == branchId && row.ReversalOfId == id, token))
        {
            return Result<PostedCarrierSettlement>.Failure(InvalidReversal);
        }

        long[] allocationIds = originals.Select(row => row.Id).ToArray();
        var carrierEntries = db.CarrierEntries.AsNoTracking().Where(row => row.BranchId == branchId && row.CompanyId == companyId);
        var originalEntries = await carrierEntries.Where(row => row.AllocationId != null &&
                allocationIds.Contains(row.AllocationId.Value) && row.Kind == CarrierEntryKind.Settlement)
            .ToDictionaryAsync(row => row.AllocationId!.Value, row => row, token);
        if (originals.Any(row => !originalEntries.TryGetValue(row.Id, out var entry) ||
            entry.SignedAmount != -row.AppliedAmount || entry.ShippingOrderId != row.ShippingOrderId || entry.ReversalOfId != null))
        {
            return Result<PostedCarrierSettlement>.Failure(InvalidReversal);
        }

        var openBalances = await carrierEntries.Where(row => shipmentIds.Contains(row.ShippingOrderId))
            .GroupBy(row => row.ShippingOrderId).Select(group => new { Id = group.Key, Balance = group.Sum(row => row.SignedAmount) })
            .ToDictionaryAsync(row => row.Id, row => row.Balance, token);
        var laterAllocations = await companyAllocations.Where(row => shipmentIds.Contains(row.ShippingOrderId) &&
                row.SettlementId > id && row.OriginalAllocationId == null &&
                !companyAllocations.Any(reversal => reversal.OriginalAllocationId == row.Id))
            .Select(row => row.ShippingOrderId).Distinct().ToArrayAsync(token);

        MoneyEntry? originalMoney = null;
        decimal? available = null;
        if (source.MoneyTransactionId is long moneyId)
        {
            var transaction = await db.MoneyTransactions.AsNoTracking().SingleOrDefaultAsync(row =>
                row.Id == moneyId && row.BranchId == branchId && row.Kind == MoneyTransactionKind.CarrierSettlement, token);
            var rows = await db.MoneyEntries.AsNoTracking().Where(row => row.BranchId == branchId &&
                row.TransactionId == moneyId).Take(2).ToArrayAsync(token);
            if (transaction is null || transaction.ReversalOfId != null || source.NetAmount == 0m || rows.Length != 1 ||
                rows[0].SignedAmount != source.NetAmount ||
                rows[0].Role != (source.NetAmount > 0m ? EntryRole.Receipt : EntryRole.Payment))
            {
                return Result<PostedCarrierSettlement>.Failure(InvalidReversal);
            }

            originalMoney = rows[0];
            try
            {
                var accounts = await financeLocks.AccountsAsync(branchId, [originalMoney.AccountId], token);
                available = accounts[originalMoney.AccountId].Balance;
            }
            catch (InvalidOperationException)
            {
                return Result<PostedCarrierSettlement>.Failure(Error.Conflict(
                    "الحساب المالي الأصلي غير متاح للعكس.", "carrier_settlement_account_unavailable"));
            }
        }
        else if (source.NetAmount != 0m || request.ShiftId is not null)
        {
            return Result<PostedCarrierSettlement>.Failure(InvalidReversal);
        }

        CarrierSettlementPlan plan;
        try
        {
            plan = CarrierSettlementRules.Reverse(originals.Select(row => new CarrierReversalLine(row.Id,
                row.ShippingOrderId, row.AppliedAmount, openBalances[row.ShippingOrderId],
                laterAllocations.Contains(row.ShippingOrderId))), available);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Result<PostedCarrierSettlement>.Failure(Error.Conflict(
                "تعذر عكس التسوية. راجع التسويات اللاحقة ورصيد الحساب المالي.", InvalidReversal.Code));
        }

        var balance = await db.CarrierBranchBalances.SingleAsync(
            row => row.BranchId == branchId && row.CompanyId == companyId, token);
        var at = clock.UtcNow;
        long? reversalMoneyId = null;
        if (originalMoney is not null)
        {
            var movement = await money.PostCarrierSettlementAsync(branchId,
                new AccountRoute(originalMoney.AccountId, request.ShiftId), plan.NetAmount, reason, token, originalMoney);
            if (movement.IsFailure)
            {
                return Result<PostedCarrierSettlement>.Failure(movement.Error);
            }

            reversalMoneyId = movement.Value.Id;
            at = movement.Value.OccurredAtUtc;
        }

        var reversal = new CarrierSettlement
        {
            BranchId = branchId, CompanyId = companyId, PostedById = actorId, PostedAtUtc = at,
            NetAmount = plan.NetAmount, ClientSettlementKey = request.ClientSettlementKey,
            ReversalOfId = id, MoneyTransactionId = reversalMoneyId, Reason = reason,
        };
        return await PersistAsync(reversal, balance, plan.Allocations,
            originalEntries.ToDictionary(pair => pair.Key, pair => pair.Value.Id), token);
    }
}
