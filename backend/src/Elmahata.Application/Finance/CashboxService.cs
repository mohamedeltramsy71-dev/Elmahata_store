using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class CashboxService(IAppDbContext db, StockBranchResolver branches, MoneyPostingService posting)
{
    private static Error AccountNotFound => Error.NotFound("الحساب المالي غير موجود.", "finance_account_not_found");

    public async Task<Result<IReadOnlyList<CashboxDrawer>>> ListDrawersAsync(int? branchId, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<IReadOnlyList<CashboxDrawer>>.Failure(branch.Error);
        }

        var rows = await db.MoneyAccounts.AsNoTracking()
            .Where(a => a.BranchId == branch.Value && a.Kind == AccountKind.Drawer && a.TerminalId.HasValue)
            .OrderBy(a => a.Name).ThenBy(a => a.Id)
            .Select(a => new CashboxDrawer(a.Id, a.BranchId, a.TerminalId!.Value, a.Name, a.IsActive,
                db.Shifts.Where(s => s.BranchId == a.BranchId && s.TerminalId == a.TerminalId && s.Status == ShiftStatus.Open)
                    .Select(s => (long?)s.Id).FirstOrDefault(), a.Balance)).ToListAsync(token);
        return Result<IReadOnlyList<CashboxDrawer>>.Success(rows);
    }

    public async Task<Result<CashboxStatement>> StatementAsync(long accountId, CashboxStatementQuery query, CancellationToken token)
    {
        var from = query.FromUtc?.UtcDateTime;
        var to = query.ToUtcExclusive?.UtcDateTime;
        if (from.HasValue && to.HasValue && from.Value >= to.Value)
        {
            return Result<CashboxStatement>.Failure(Error.Validation("بداية الفترة يجب أن تسبق نهايتها."));
        }

        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var account = await db.MoneyAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, token);
        if (account is null)
        {
            return Result<CashboxStatement>.Failure(AccountNotFound);
        }

        var ledger = db.MoneyEntries.AsNoTracking().Where(e => e.BranchId == account.BranchId && e.AccountId == accountId);
        decimal opening = from is DateTime start
            ? await ledger.Where(e => e.CreatedAtUtc < start).OrderByDescending(e => e.Id)
                .Select(e => (decimal?)e.BalanceAfter).FirstOrDefaultAsync(token) ?? 0m
            : 0m;
        var period = ledger;
        if (from is DateTime lowerBound)
        {
            period = period.Where(e => e.CreatedAtUtc >= lowerBound);
        }

        if (to is DateTime upperBound)
        {
            period = period.Where(e => e.CreatedAtUtc < upperBound);
        }
        var totals = await period.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(),
            Inflow = g.Sum(e => e.SignedAmount > 0 ? e.SignedAmount : 0m),
            Outflow = g.Sum(e => e.SignedAmount < 0 ? -e.SignedAmount : 0m),
        }).SingleOrDefaultAsync(token);

        var rows = await (from entry in period
                          join header in db.MoneyTransactions.AsNoTracking() on entry.TransactionId equals header.Id
                          where header.BranchId == account.BranchId
                          orderby entry.Id descending
                          select new CashboxStatementLine(entry.Id, header.Id, header.Kind, entry.Role,
                              header.Number ?? db.CustomerPayments.Where(p => p.Id == header.CustomerPaymentId)
                                  .Select(p => p.Number).FirstOrDefault()
                                  ?? db.SupplierPayments.Where(p => p.Id == header.SupplierPaymentId)
                                      .Select(p => p.Number).FirstOrDefault(),
                              header.OccurredAtUtc, header.ActorId, entry.ShiftId, entry.SignedAmount, entry.BalanceAfter,
                              header.Reason, header.Reference, header.CustomerPaymentId, header.SupplierPaymentId, header.SourceEvent))
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(token);

        var page = new PagedResult<CashboxStatementLine>(rows, query.Page, query.PageSize, totals?.Count ?? 0);
        decimal inflow = totals?.Inflow ?? 0;
        decimal outflow = totals?.Outflow ?? 0;
        await snapshot.CommitAsync(token);
        return Result<CashboxStatement>.Success(new(account.Id, account.BranchId, account.Kind, account.Name,
            from, to, opening, inflow, outflow, opening + inflow - outflow, page));
    }

    public async Task<Result<CashboxTransfer>> TransferAsync(CashboxTransferRequest request, CancellationToken token)
    {
        string reason = request.Reason.Trim();
        var cashAmount = new CashAmountAttribute();
        if (request.FromAccountId <= 0 || request.ToAccountId <= 0 || request.FromAccountId == request.ToAccountId
            || request.Amount is not > 0m || !cashAmount.IsValid(request.Amount)
            || !cashAmount.IsValid(request.FeeAmount) || reason.Length is 0 or > 300
            || (request.FeeAmount > 0m) != request.FeeAccountId.HasValue
            || (request.FeeAccountId is long payer && payer != request.FromAccountId && payer != request.ToAccountId))
        {
            return Result<CashboxTransfer>.Failure(Error.Validation("راجع طرفي التحويل والمبلغ والسبب وحساب الرسم."));
        }

        var accounts = await db.MoneyAccounts.AsNoTracking()
            .Where(a => a.Id == request.FromAccountId || a.Id == request.ToAccountId)
            .Select(a => new { a.Id, a.BranchId }).ToDictionaryAsync(a => a.Id, token);
        if (!accounts.TryGetValue(request.FromAccountId, out var from) || !accounts.TryGetValue(request.ToAccountId, out var to))
        {
            return Result<CashboxTransfer>.Failure(AccountNotFound);
        }

        if (from.BranchId != to.BranchId)
        {
            return Result<CashboxTransfer>.Failure(
                Error.Conflict("طرفا التحويل يجب أن يكونا من نفس الفرع.", "finance_transfer_branch_mismatch"));
        }

        var order = new TransferOrder(from.BranchId, new(from.Id, request.FromShiftId),
            new(to.Id, request.ToShiftId), request.Amount.Value, reason, request.FeeAmount, request.FeeAccountId);
        MoneyTransaction header;
        try
        {
            header = await posting.TransferAsync(order, token);
        }
        catch (UnauthorizedAccessException)
        {
            return Result<CashboxTransfer>.Failure(Error.Forbidden("لا تملك صلاحية التحويل على هذا الحساب أو الدرج."));
        }
        catch (ArgumentException e) when (e.ParamName == "value" ||
            e.Message is "Invalid account or shift." or "Invalid drawer or wallet details.")
        {
            return Result<CashboxTransfer>.Failure(
                Error.Conflict("راجع حدود الرصيد والورديات المحددة.", "finance_invalid_movement"));
        }
        catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
        {
            return Result<CashboxTransfer>.Failure(Error.Conflict("الرصيد المتاح لا يكفي.", "finance_insufficient_funds"));
        }
        catch (InvalidOperationException e) when (e.Message is "An open shift in the same branch is required."
            or "Finance is not active for this branch." or "Account unavailable." or "Wallet method unavailable."
            or "Posting predates activation." or "Account chronology or ledger balance mismatch.")
        {
            return Result<CashboxTransfer>.Failure(
                Error.Conflict("الحساب أو الوردية غير متاحين للترحيل.", "finance_movement_unavailable"));
        }

        var entries = await db.MoneyEntries.AsNoTracking().Where(e => e.TransactionId == header.Id
                && e.BranchId == header.BranchId).OrderBy(e => e.LineNo)
            .Select(e => new CashboxTransferEntry(e.AccountId, e.ShiftId, e.Role, e.SignedAmount, e.BalanceAfter))
            .ToListAsync(token);
        return Result<CashboxTransfer>.Success(new(header.Id, header.BranchId, header.Number, header.OccurredAtUtc,
            header.ActorId, order.Amount, order.Fee, header.Reason, entries));
    }

    public async Task<Result<CashboxReversal>> ReverseAsync(long id, CashboxReversalRequest request, bool feeOnly, CancellationToken token)
    {
        var reason = request.Reason.Trim();
        if (reason.Length is 0 or > 300)
        {
            return Result<CashboxReversal>.Failure(Error.Validation("سجّل سبب العكس أو استرداد الرسم."));
        }

        Result<MoneyTransaction> posted;
        try
        {
            posted = await posting.ReverseAsync(id, request.FromShiftId, request.ToShiftId, request.RecoverFee, feeOnly, reason, token);
        }
        catch (UnauthorizedAccessException)
        {
            return Result<CashboxReversal>.Failure(Error.Forbidden("لا تملك صلاحية العكس على هذا الحساب أو الدرج."));
        }
        catch (ArgumentException e) when (e.ParamName == "value"
            || e.Message is "Invalid account or shift." or "Invalid drawer or wallet details.")
        {
            return Result<CashboxReversal>.Failure(Error.Conflict("راجع حدود الرصيد والورديات المحددة.", "finance_invalid_movement"));
        }
        catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
        {
            return Result<CashboxReversal>.Failure(Error.Conflict("الرصيد المتاح لا يكفي للعكس.", "finance_insufficient_funds"));
        }
        catch (InvalidOperationException e) when (e.Message is "An open shift in the same branch is required."
            or "Finance is not active for this branch." or "Account unavailable." or "Wallet method unavailable."
            or "Posting predates activation." or "Account chronology or ledger balance mismatch.")
        {
            return Result<CashboxReversal>.Failure(
                Error.Conflict("الحساب أو الوردية غير متاحين للترحيل.", "finance_movement_unavailable"));
        }

        if (posted.IsFailure)
        {
            return Result<CashboxReversal>.Failure(posted.Error);
        }

        var header = posted.Value;
        var entries = await db.MoneyEntries.AsNoTracking().Where(e => e.TransactionId == header.Id
                && e.BranchId == header.BranchId).OrderBy(e => e.LineNo)
            .Select(e => new CashboxTransferEntry(e.AccountId, e.ShiftId, e.Role, e.SignedAmount, e.BalanceAfter))
            .ToListAsync(token);
        return Result<CashboxReversal>.Success(new(header.Id, header.BranchId, id, header.Kind, header.Number,
            header.OccurredAtUtc, header.ActorId, header.Reason, entries));
    }

    public async Task<Result<CashboxMovement>> MoveAsync(CashboxMovementRequest request, bool withdrawal, CancellationToken token)
    {
        string reason = request.Reason.Trim();
        if (request.Amount is not > 0m || !new CashAmountAttribute().IsValid(request.Amount) || reason.Length is 0 or > 300)
        {
            return Result<CashboxMovement>.Failure(Error.Validation("سجّل مبلغًا موجبًا وسبب الحركة."));
        }

        var account = await db.MoneyAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AccountId, token);
        if (account is null)
        {
            return Result<CashboxMovement>.Failure(AccountNotFound);
        }

        decimal signed = withdrawal ? -request.Amount.Value : request.Amount.Value;
        MoneyTransaction header;
        try
        {
            header = await posting.MoveAsync(account.BranchId, new(account.Id, request.ShiftId), signed, reason, token);
        }
        catch (UnauthorizedAccessException)
        {
            return Result<CashboxMovement>.Failure(Error.Forbidden("لا تملك صلاحية الحركة على هذا الحساب أو الدرج."));
        }
        catch (ArgumentException e) when (e.ParamName == "value" || e.Message is "Invalid account or shift." or "Invalid drawer or wallet details.")
        {
            return Result<CashboxMovement>.Failure(Error.Conflict("راجع حدود الرصيد والوردية المحددة.", "finance_invalid_movement"));
        }
        catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
        {
            return Result<CashboxMovement>.Failure(Error.Conflict("الرصيد المتاح لا يكفي.", "finance_insufficient_funds"));
        }
        catch (InvalidOperationException e) when (e.Message is "An open shift in the same branch is required."
            or "Finance is not active for this branch." or "Account unavailable." or "Wallet method unavailable."
            or "Posting predates activation." or "Account chronology or ledger balance mismatch.")
        {
            return Result<CashboxMovement>.Failure(Error.Conflict("الحساب أو الوردية غير متاحين للترحيل.", "finance_movement_unavailable"));
        }

        var entry = await db.MoneyEntries.AsNoTracking().SingleAsync(e => e.TransactionId == header.Id
            && e.BranchId == header.BranchId, token);
        return Result<CashboxMovement>.Success(new(header.Id, header.BranchId, entry.AccountId, entry.ShiftId,
            header.Kind, header.Number, header.OccurredAtUtc, entry.SignedAmount, entry.BalanceAfter, header.Reason));
    }
}
