using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Application.Stock;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed partial class CarrierSettlementService(IAppDbContext db, StockBranchResolver branches, IShippingRowLocks locks,
    ISaleInvoiceLock invoices, IShiftRowLock shifts, MoneyPostingService money, IDocumentNumberService numbers,
    IClock clock, ICurrentUser user, IActivityLogger activity, ISaveConflictDetector conflicts, IFinanceRowLocks financeLocks)
{
    private static readonly Error InvalidAllocation = Error.Conflict(
        "التخصيص لا يطابق الرصيد المتاح للشحنة. حدّث المعاينة وراجع المبلغ.", "carrier_allocation_unavailable");
    private static readonly Error KeyConflict = Error.Conflict(
        "مفتاح التسوية مستخدم بالفعل مع بيانات أخرى.", "carrier_settlement_key_conflict");

    public async Task<Result<CarrierSettlementPreview>> PreviewAsync(CarrierSettlementPreviewRequest request,
        CancellationToken token)
    {
        var branch = await ResolveBranchAsync(request, token);
        if (branch.IsFailure)
        {
            return Result<CarrierSettlementPreview>.Failure(branch.Error);
        }

        var plan = await PlanAsync(request, branch.Value, token);
        return plan.IsSuccess
            ? Result<CarrierSettlementPreview>.Success(new(request.CompanyId, branch.Value, plan.Value.NetAmount,
                plan.Value.MovesMoney, plan.Value.Allocations))
            : Result<CarrierSettlementPreview>.Failure(plan.Error);
    }

    // The API idempotency filter owns the transaction and commits only a successful result.
    public async Task<Result<PostedCarrierSettlement>> PostAsync(PostCarrierSettlementRequest request, CancellationToken token)
    {
        var branch = await ResolveBranchAsync(request, token);
        if (branch.IsFailure)
        {
            return Result<PostedCarrierSettlement>.Failure(branch.Error);
        }

        if (request.ClientSettlementKey == Guid.Empty || request.AccountId is <= 0 || request.ShiftId is <= 0)
        {
            return Result<PostedCarrierSettlement>.Failure(Error.Validation("راجع مفتاح التسوية وحساب الأموال والوردية."));
        }

        if (user.UserId is not int actorId)
        {
            return Result<PostedCarrierSettlement>.Failure(Error.Unauthorized("يجب تسجيل الدخول."));
        }

        int branchId = branch.Value;
        var ids = request.Lines.Select(line => line.ShippingOrderId).Order().ToArray();
        await LockShipmentsAsync(branchId, request.CompanyId, ids, request.ShiftId, token);
        await locks.CarrierBalanceAsync(request.CompanyId, branchId, token);

        var existing = await db.CarrierSettlements.AsNoTracking().SingleOrDefaultAsync(
            row => row.BranchId == branchId && row.ClientSettlementKey == request.ClientSettlementKey, token);
        if (existing is not null)
        {
            return await ReplayAsync(existing, request, token);
        }

        var plan = await PlanAsync(request, branchId, token);
        if (plan.IsFailure)
        {
            return Result<PostedCarrierSettlement>.Failure(plan.Error);
        }

        if (plan.Value.MovesMoney != request.AccountId.HasValue || (!plan.Value.MovesMoney && request.ShiftId.HasValue))
        {
            return Result<PostedCarrierSettlement>.Failure(Error.Validation(
                "حدد حساب الأموال للتوريد أو الدفع، واترك الحساب والوردية فارغين للمقاصة الصفرية."));
        }

        var balance = await db.CarrierBranchBalances.SingleAsync(
            row => row.BranchId == branchId && row.CompanyId == request.CompanyId, token);
        var reason = Clean(request.Reason);
        long? moneyId = null;
        var at = clock.UtcNow;
        if (request.AccountId is long accountId)
        {
            var posted = await money.PostCarrierSettlementAsync(branchId, new AccountRoute(accountId, request.ShiftId),
                plan.Value.NetAmount, reason ?? "تسوية شركة شحن", token);
            if (posted.IsFailure)
            {
                return Result<PostedCarrierSettlement>.Failure(posted.Error);
            }

            moneyId = posted.Value.Id;
            at = posted.Value.OccurredAtUtc;
        }

        var header = new CarrierSettlement
        {
            BranchId = branchId,
            CompanyId = request.CompanyId,
            PostedAtUtc = at,
            PostedById = actorId,
            NetAmount = plan.Value.NetAmount,
            ClientSettlementKey = request.ClientSettlementKey,
            MoneyTransactionId = moneyId,
            ExternalReference = Clean(request.ExternalReference),
            Reason = reason,
        };
        return await PersistAsync(header, balance, plan.Value.Allocations, null, token);
    }

    private async Task<Result<PostedCarrierSettlement>> PersistAsync(CarrierSettlement header, CarrierBranchBalance balance,
        IReadOnlyList<CarrierAllocation> planned, IReadOnlyDictionary<long, long>? originalEntries, CancellationToken token)
    {
        header.Number = (await numbers.NextAsync(header.BranchId, DocumentType.CarrierSettlement, token)).Text;
        db.CarrierSettlements.Add(header);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            return Result<PostedCarrierSettlement>.Failure(KeyConflict);
        }

        var ordered = planned.OrderBy(line => line.ShippingOrderId).ToArray();
        foreach (var line in ordered)
        {
            var allocation = new CarrierSettlementAllocation
            {
                BranchId = header.BranchId, CompanyId = header.CompanyId, SettlementId = header.Id,
                ShippingOrderId = line.ShippingOrderId, AppliedAmount = line.AppliedAmount,
                OriginalAllocationId = line.OriginalAllocationId,
            };
            db.CarrierAllocations.Add(allocation);
            await db.SaveChangesAsync(token);

            balance.Balance += line.CarrierLedgerAmount;
            if (balance.UpdatedAtUtc < header.PostedAtUtc)
            {
                balance.UpdatedAtUtc = header.PostedAtUtc;
            }

            db.CarrierEntries.Add(new CarrierEntry
            {
                BranchId = header.BranchId, CompanyId = header.CompanyId, ShippingOrderId = line.ShippingOrderId,
                Kind = originalEntries is null ? CarrierEntryKind.Settlement : CarrierEntryKind.SettlementReversal,
                SignedAmount = line.CarrierLedgerAmount, BalanceAfter = balance.Balance,
                AllocationId = allocation.Id, OccurredAtUtc = header.PostedAtUtc, ActorId = header.PostedById,
                ReversalOfId = originalEntries?[line.OriginalAllocationId!.Value],
                Reason = header.ReversalOfId is not null ? header.Reason : null,
            });
            await db.SaveChangesAsync(token);
        }

        var action = header.ReversalOfId is null ? ActivityActions.CarrierSettlementPosted : ActivityActions.CarrierSettlementReversed;
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.CarrierSettlement,
            header.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(header.PostedById, header.BranchId),
            NewValues = new { header.Number, header.CompanyId, header.NetAmount, header.MoneyTransactionId,
                header.ReversalOfId, AllocationCount = ordered.Length },
            Reason = header.ReversalOfId is not null ? header.Reason : null,
        });
        await db.SaveChangesAsync(token);
        return Result<PostedCarrierSettlement>.Success(ToPosted(header,
            ordered.Select(line => new CarrierSettlementLine(line.ShippingOrderId, line.AppliedAmount)).ToArray()));
    }

    private async Task LockShipmentsAsync(int branchId, int companyId, long[] ids, long? requestedShiftId, CancellationToken token)
    {
        if (requestedShiftId is long shiftId)
        {
            await shifts.AcquireAsync(shiftId, token);
        }

        var invoiceIds = await db.ShippingOrders.AsNoTracking().Where(row => row.BranchId == branchId &&
                row.CompanyId == companyId && ids.Contains(row.Id) && row.SaleInvoiceId != null)
            .Select(row => row.SaleInvoiceId!.Value).Distinct().OrderBy(id => id).ToArrayAsync(token);
        foreach (long invoiceId in invoiceIds)
        {
            await invoices.AcquireAsync(invoiceId, branchId, token);
        }

        await locks.OrdersAsync(branchId, ids, token);
    }

    private async Task<Result<int>> ResolveBranchAsync(CarrierSettlementPreviewRequest request, CancellationToken token)
    {
        if (request.Lines is not { Length: > 0 and <= 200 } ||
            request.Lines.Any(line => line is null || line.ShippingOrderId <= 0) ||
            request.Lines.Select(line => line.ShippingOrderId).Distinct().Count() != request.Lines.Length)
        {
            return Result<int>.Failure(Error.Validation("حدد الشحنات مرة واحدة لكل شحنة."));
        }

        var branch = await branches.ResolveAsync(request.BranchId, token);
        if (branch.IsFailure)
        {
            return branch;
        }

        return await db.ShippingCompanies.AnyAsync(row => row.Id == request.CompanyId, token)
            ? branch
            : Result<int>.Failure(Error.NotFound("شركة الشحن غير موجودة.", "shipping_company_not_found"));
    }

    private async Task<Result<CarrierSettlementPlan>> PlanAsync(CarrierSettlementPreviewRequest request, int branchId,
        CancellationToken token)
    {
        var ids = request.Lines.Select(line => line.ShippingOrderId).ToArray();
        var balances = await db.ShippingOrders.AsNoTracking()
            .Where(order => order.BranchId == branchId && order.CompanyId == request.CompanyId && ids.Contains(order.Id))
            .Select(order => new
            {
                order.Id,
                Balance = db.CarrierEntries.Where(entry => entry.BranchId == branchId &&
                    entry.CompanyId == request.CompanyId && entry.ShippingOrderId == order.Id)
                    .Sum(entry => (decimal?)entry.SignedAmount) ?? 0m,
            }).ToDictionaryAsync(row => row.Id, row => row.Balance, token);
        if (balances.Count != ids.Length)
        {
            return Result<CarrierSettlementPlan>.Failure(InvalidAllocation);
        }

        try
        {
            return Result<CarrierSettlementPlan>.Success(CarrierSettlementRules.Allocate(request.Lines.Select(line =>
                new CarrierAllocationRequest(line.ShippingOrderId, balances[line.ShippingOrderId], line.AppliedAmount))));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Result<CarrierSettlementPlan>.Failure(InvalidAllocation);
        }
    }

    private async Task<Result<PostedCarrierSettlement>> ReplayAsync(CarrierSettlement header,
        PostCarrierSettlementRequest request, CancellationToken token)
    {
        if (header.CompanyId != request.CompanyId || header.ReversalOfId != null ||
            header.ExternalReference != Clean(request.ExternalReference) || header.Reason != Clean(request.Reason))
        {
            return Result<PostedCarrierSettlement>.Failure(KeyConflict);
        }

        var lines = await db.CarrierAllocations.AsNoTracking().Where(row => row.BranchId == header.BranchId &&
                row.CompanyId == header.CompanyId && row.SettlementId == header.Id)
            .OrderBy(row => row.ShippingOrderId)
            .Select(row => new CarrierSettlementLine(row.ShippingOrderId, row.AppliedAmount)).ToArrayAsync(token);
        var route = header.MoneyTransactionId is long moneyId
            ? await db.MoneyEntries.AsNoTracking().Where(row => row.BranchId == header.BranchId && row.TransactionId == moneyId)
                .Select(row => new AccountRoute(row.AccountId, row.ShiftId)).SingleAsync(token)
            : null;
        return lines.SequenceEqual(request.Lines.OrderBy(line => line.ShippingOrderId)) &&
            route?.AccountId == request.AccountId && route?.ShiftId == request.ShiftId
            ? Result<PostedCarrierSettlement>.Success(ToPosted(header, lines))
            : Result<PostedCarrierSettlement>.Failure(KeyConflict);
    }

    private static PostedCarrierSettlement ToPosted(CarrierSettlement header, IReadOnlyList<CarrierSettlementLine> lines) =>
        new(header.Id, header.Number, header.CompanyId, header.BranchId, header.NetAmount,
            header.PostedAtUtc, header.MoneyTransactionId, lines, header.ReversalOfId);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
