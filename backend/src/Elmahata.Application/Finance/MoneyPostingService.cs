using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed record AccountRoute(long AccountId, long? ShiftId = null);

public sealed record TransferOrder(int BranchId, AccountRoute From, AccountRoute To, decimal Amount,
    string Reason, decimal Fee = 0, long? FeeAccountId = null);

/// <summary>Writes under the caller's transaction. Callers commit only on success and discard failed scopes.</summary>
public sealed class MoneyPostingService(
    IAppDbContext db, IShiftRowLock shifts, IFinanceRowLocks locks, IDocumentNumberService numbers,
    ICurrentUser actor, PermissionService permissions, IClock clock, IActivityLogger activity)
{
    public async Task<MoneyTransaction> TransferAsync(TransferOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.FeeAccountId is long feeId && feeId != order.From.AccountId && feeId != order.To.AccountId)
        {
            throw new ArgumentException("The fee must be charged to a transfer endpoint.", nameof(order));
        }

        var batch = await PrepareAsync(order.BranchId, "Cashbox.Transfer", [order.From, order.To], cancellationToken);
        var plan = FinanceRules.Transfer(batch.Target(order.From), batch.Target(order.To), order.Amount, order.Fee,
            order.FeeAccountId.HasValue ? batch.Target(order.FeeAccountId == order.From.AccountId ? order.From : order.To) : null);
        return await WriteAsync(batch, plan, MoneyTransactionKind.Transfer, order.Reason, cancellationToken);
    }

    public async Task<MoneyTransaction> MoveAsync(int branchId, AccountRoute route, decimal signedAmount,
        string reason, CancellationToken cancellationToken)
    {
        var batch = await PrepareAsync(branchId, "Cashbox.Create", [route], cancellationToken);
        var plan = FinanceRules.Movement(branchId, batch.Target(route), signedAmount);
        var kind = signedAmount > 0 ? MoneyTransactionKind.Deposit : MoneyTransactionKind.Withdrawal;
        return await WriteAsync(batch, plan, kind, reason, cancellationToken);
    }

    internal async Task<Result<MoneyTransaction>> PostCarrierSettlementAsync(int branchId, AccountRoute route,
        decimal netAmount, string reason, CancellationToken token, MoneyEntry? original = null)
    {
        LockedBatch batch;
        PostingPlan plan;
        try
        {
            batch = await PrepareAsync(branchId, original is null ? "CarrierSettlements.Create" : "CarrierSettlements.Reverse",
                [route], token);
            plan = original is null
                ? FinanceRules.Movement(branchId, batch.Target(route), netAmount)
                : FinanceRules.Reverse(PostingPlan.FromRecordedEntries(branchId,
                    [new PlannedEntry(original.AccountId, original.ShiftId, original.Role, original.SignedAmount, original.BalanceAfter)]),
                    batch.Target(route));
        }
        catch (UnauthorizedAccessException)
        {
            return Result<MoneyTransaction>.Failure(Error.Forbidden("لا تملك صلاحية استخدام الحساب أو الوردية."));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict(
                "راجع تفعيل المالية والحساب والوردية والرصيد المتاح.", "carrier_settlement_account_unavailable"));
        }

        var header = await WriteAsync(batch, plan, MoneyTransactionKind.CarrierSettlement, reason, token, original?.TransactionId);
        return Result<MoneyTransaction>.Success(header);
    }

    internal async Task<Result<MoneyTransaction>> PostWebReceiptAsync(int branchId, long walletId, decimal amount,
        string normalizedReference, string orderNumber, CancellationToken token)
    {
        var route = new AccountRoute(walletId);
        LockedBatch batch;
        PostingPlan plan;
        try
        {
            batch = await PrepareAsync(branchId, "WebPaymentProofs.Approve", [route], token);
            var wallet = batch.Accounts[walletId];
            if (wallet.Kind != AccountKind.Wallet || !wallet.IsActive)
                return Result<MoneyTransaction>.Failure(Error.Conflict("محفظة الاستلام غير متاحة.", "web_receipt_wallet_unavailable"));

            plan = FinanceRules.Movement(branchId, batch.Target(route), amount);
        }
        catch (UnauthorizedAccessException)
        {
            return Result<MoneyTransaction>.Failure(Error.Forbidden("لا توجد صلاحية لاعتماد القبض."));
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("راجع تفعيل الفرع والمحفظة.", "web_receipt_wallet_unavailable"));
        }

        if (await db.WebReceipts.AsNoTracking().AnyAsync(row => row.BranchId == branchId &&
            row.WalletAccountId == walletId && row.NormalizedReference == normalizedReference, token))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("مرجع التحويل اتسجّل على المحفظة بالفعل.", "web_receipt_reference_used"));
        }

        return Result<MoneyTransaction>.Success(await WriteAsync(batch, plan, MoneyTransactionKind.WebReceipt,
            $"Web order {orderNumber}", token, reference: normalizedReference));
    }

    internal async Task<Result<MoneyTransaction>> PostWebRefundAsync(int branchId, AccountRoute route, decimal amount,
        string reference, string orderNumber, CancellationToken token)
    {
        LockedBatch batch;
        PostingPlan plan;
        try
        {
            batch = await PrepareAsync(branchId, "WebRefunds.Pay", [route], token);
            var account = batch.Accounts[route.AccountId];
            if ((account.Kind == AccountKind.Drawer) != route.ShiftId.HasValue)
                return Result<MoneyTransaction>.Failure(Error.Conflict("صرف الرد من الدرج يتطلب وردية مفتوحة مطابقة.", "web_refund_account_unavailable"));
            plan = FinanceRules.Movement(branchId, batch.Target(route), -amount);
        }
        catch (UnauthorizedAccessException)
        {
            return Result<MoneyTransaction>.Failure(Error.Forbidden("لا تملك صلاحية الصرف من الحساب المحدد."));
        }
        catch (InvalidOperationException exception) when (exception.Message == "Insufficient funds.")
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("الرصيد لا يكفي لصرف المرتجع.", "finance_insufficient_funds"));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict(
                "الحساب أو الوردية غير متاحين لصرف المرتجع.", "web_refund_account_unavailable"));
        }

        if (route.ShiftId is null && await db.WebRefundPayments.AnyAsync(row => row.BranchId == branchId &&
            row.AccountId == route.AccountId && row.ShiftId == null && row.Reference == reference, token))
            return Result<MoneyTransaction>.Failure(Error.Conflict("مرجع الصرف مستخدم في المحفظة.", "web_refund_reference_used"));

        return Result<MoneyTransaction>.Success(await WriteAsync(batch, plan, MoneyTransactionKind.WebRefund,
            $"Web refund {orderNumber}", token, reference: reference));
    }

    public async Task<Result<MoneyTransaction>> PostExpenseAsync(int branchId, AccountRoute route, int categoryId,
        decimal amount, string reason, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        var batch = await PrepareAsync(branchId, "Expenses.Create", [route], token);
        await locks.ExpenseCategoryAsync(branchId, categoryId, token);
        var category = await db.ExpenseCategories.AsNoTracking().SingleOrDefaultAsync(
            c => c.Id == categoryId && c.BranchId == branchId, token);
        if (category is not { IsActive: true, SystemKind: null })
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict(
                "اختر تصنيف مصروف يدوي نشطًا في نفس الفرع.", "expense_category_unavailable"));
        }

        var plan = FinanceRules.Movement(branchId, batch.Target(route), -amount);
        var header = await WriteAsync(batch, plan, MoneyTransactionKind.DirectExpense, reason, token, directCategory: category);
        return Result<MoneyTransaction>.Success(header);
    }

    public async Task<Result<MoneyTransaction>> ReverseExpenseAsync(long id, long? shiftId, string reason, CancellationToken token)
    {
        var expense = await db.Expenses.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, token);
        if (expense is null)
        {
            return Result<MoneyTransaction>.Failure(Error.NotFound("المصروف غير موجود.", "expense_not_found"));
        }

        if (expense.ExpenseKind != ExpenseKind.Direct || expense.ReversalOfExpenseId.HasValue
            || expense.SignedAmount <= 0m || expense.MoneyTransactionId is not long transactionId)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict(
                "استخدم مسار المستند الأصلي لعكس هذا المصروف.", "expense_reversal_not_allowed"));
        }

        var original = await db.MoneyTransactions.AsNoTracking().SingleOrDefaultAsync(
            t => t.BranchId == expense.BranchId && t.Id == transactionId && t.Kind == MoneyTransactionKind.DirectExpense, token);
        var entries = await db.MoneyEntries.AsNoTracking()
            .Where(e => e.BranchId == expense.BranchId && e.TransactionId == transactionId)
            .Select(e => new PlannedEntry(e.AccountId, e.ShiftId, e.Role, e.SignedAmount, e.BalanceAfter)).ToListAsync(token);
        if (original is null || entries.Count != 1 || entries[0].Role != EntryRole.Payment
            || entries[0].SignedAmount != -expense.SignedAmount)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("قيد المصروف الأصلي غير مطابق.", "finance_original_inconsistent"));
        }

        var route = new AccountRoute(entries[0].AccountId, shiftId);
        var batch = await PrepareAsync(expense.BranchId, "Expenses.Reverse", [route], token);
        if (await db.Expenses.AnyAsync(e => e.BranchId == expense.BranchId && e.ReversalOfExpenseId == id, token))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("المصروف معكوس بالفعل.", "expense_already_reversed"));
        }

        var plan = FinanceRules.Reverse(PostingPlan.FromRecordedEntries(expense.BranchId, entries), batch.Target(route));
        var header = await WriteAsync(batch, plan, MoneyTransactionKind.Reversal, reason, token,
            transactionId, expense, original.Number);
        return Result<MoneyTransaction>.Success(header);
    }

    public async Task<Result<MoneyTransaction>> ReverseAsync(long id, long? fromShiftId, long? toShiftId,
        bool recoverFee, bool feeOnly, string reason, CancellationToken token)
    {
        var original = await db.MoneyTransactions.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, token);
        if (original is null)
        {
            return Result<MoneyTransaction>.Failure(Error.NotFound("الحركة المالية غير موجودة.", "finance_transaction_not_found"));
        }

        bool transfer = original.Kind == MoneyTransactionKind.Transfer;
        if ((!transfer && original.Kind is not (MoneyTransactionKind.Deposit or MoneyTransactionKind.Withdrawal))
            || (!transfer && (recoverFee || feeOnly || toShiftId.HasValue)))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict(
                "استخدم مسار المستند الأصلي لعكس هذه الحركة.", "finance_reversal_not_allowed"));
        }

        var rows = await db.MoneyEntries.AsNoTracking().Where(e => e.TransactionId == id && e.BranchId == original.BranchId)
            .OrderBy(e => e.LineNo).Select(e => new PlannedEntry(e.AccountId, e.ShiftId, e.Role, e.SignedAmount, e.BalanceAfter))
            .ToListAsync(token);
        if (transfer
            ? rows.Count is < 2 or > 3 || rows[0].Role != EntryRole.TransferOut || rows[1].Role != EntryRole.TransferIn
                || rows[0].SignedAmount != -rows[1].SignedAmount || rows[0].AccountId == rows[1].AccountId
                || (rows.Count == 3 && (rows[2].Role != EntryRole.Fee
                    || (rows[2].AccountId != rows[0].AccountId && rows[2].AccountId != rows[1].AccountId)))
            : rows.Count != 1 || rows[0].Role !=
                (original.Kind == MoneyTransactionKind.Deposit ? EntryRole.Receipt : EntryRole.Payment))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("قيود الحركة الأصلية غير متطابقة.", "finance_original_inconsistent"));
        }

        var from = new AccountRoute(rows[0].AccountId, fromShiftId);
        var to = transfer ? new AccountRoute(rows[1].AccountId, toShiftId) : null;
        var feeRoute = rows.Count == 3 ? rows[2].AccountId == from.AccountId ? from : to : null;
        if ((feeOnly || recoverFee) && feeRoute is null)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("الحركة الأصلية بدون رسم قابل للاسترداد.", "finance_no_fee"));
        }

        AccountRoute[] routes = feeOnly ? [feeRoute!] : to is null ? [from] : [from, to];
        var batch = await PrepareAsync(original.BranchId, "Cashbox.Reverse", routes, token);

        if (!feeOnly && await db.MoneyTransactions.AnyAsync(t => t.ReversalOfId == id && t.BranchId == original.BranchId, token))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("الحركة معكوسة بالفعل.", "finance_already_reversed"));
        }

        Expense? fee = null;
        if (feeOnly || recoverFee)
        {
            fee = await db.Expenses.AsNoTracking().SingleOrDefaultAsync(e => e.BranchId == original.BranchId
                && e.MoneyTransactionId == original.Id && e.ExpenseKind == ExpenseKind.TransferFee, token);
            if (fee is null || fee.SignedAmount != -rows[2].SignedAmount)
            {
                return Result<MoneyTransaction>.Failure(Error.Conflict("مصروف الرسم غير مطابق للقيد.", "finance_original_inconsistent"));
            }

            if (await db.Expenses.AnyAsync(e => e.BranchId == original.BranchId && e.ReversalOfExpenseId == fee.Id, token))
            {
                return Result<MoneyTransaction>.Failure(Error.Conflict("تم تسجيل استرداد الرسم بالفعل.", "finance_fee_already_refunded"));
            }
        }

        var originalPlan = PostingPlan.FromRecordedEntries(original.BranchId, rows);
        var plan = feeOnly ? FinanceRules.RefundFee(originalPlan, batch.Target(feeRoute!), alreadyRefunded: false)
            : FinanceRules.Reverse(originalPlan, batch.Target(to ?? from), to is null ? null : batch.Target(from),
                fee is null ? null : batch.Target(feeRoute!));
        var header = await WriteAsync(batch, plan, feeOnly ? MoneyTransactionKind.FeeRefund : MoneyTransactionKind.Reversal,
            reason, token, feeOnly ? null : original.Id, fee, original.Number);
        return Result<MoneyTransaction>.Success(header);
    }

    internal async Task<Result<MoneyTransaction>> PostAdvanceAsync(int branchId, int employeeId, AccountRoute route,
        decimal amount, string reason, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        var batch = await PrepareAsync(branchId, "Employees.Advance", [route], token, employeeId);
        if (batch.Employee is not { IsActive: true })
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("الموظف غير نشط.", "employee_inactive"));
        }

        var plan = FinanceRules.Movement(branchId, batch.Target(route), -amount);
        var header = await WriteAsync(batch, plan, MoneyTransactionKind.EmployeeAdvance, reason, token);
        return Result<MoneyTransaction>.Success(header);
    }

    internal async Task<Result<MoneyTransaction>> ReverseAdvanceAsync(EmployeeAdvance advance, long? shiftId,
        string reason, CancellationToken token)
    {
        var original = await db.MoneyTransactions.AsNoTracking().SingleOrDefaultAsync(t =>
            t.BranchId == advance.BranchId && t.Id == advance.MoneyTransactionId
            && t.Kind == MoneyTransactionKind.EmployeeAdvance, token);
        var entries = await db.MoneyEntries.AsNoTracking()
            .Where(e => e.BranchId == advance.BranchId && e.TransactionId == advance.MoneyTransactionId)
            .Select(e => new PlannedEntry(e.AccountId, e.ShiftId, e.Role, e.SignedAmount, e.BalanceAfter)).ToListAsync(token);
        if (original is null || entries.Count != 1 || entries[0].Role != EntryRole.Payment
            || entries[0].SignedAmount != -advance.Amount)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("قيد السلفة الأصلي غير متسق.", "finance_original_inconsistent"));
        }

        var route = new AccountRoute(entries[0].AccountId, shiftId);
        var batch = await PrepareAsync(advance.BranchId, "Employees.ReverseAdvance", [route], token, advance.EmployeeId);
        if (await db.MoneyTransactions.AnyAsync(t => t.BranchId == advance.BranchId && t.ReversalOfId == original.Id, token))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("تم عكس السلفة بالفعل.", "advance_already_reversed"));
        }

        // Deductions are relevant across branches, including after an employee transfer.
        if (await db.AdvanceDeductions.IgnoreQueryFilters().AnyAsync(d => d.AdvanceId == advance.Id, token))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("السلفة مرتبطة بخصم مرتب وتحتاج إلى تسوية.", "advance_has_deductions"));
        }

        var plan = FinanceRules.Reverse(PostingPlan.FromRecordedEntries(advance.BranchId, entries), batch.Target(route));
        var header = await WriteAsync(batch, plan, MoneyTransactionKind.Reversal, reason, token, original.Id, reference: original.Number);
        return Result<MoneyTransaction>.Success(header);
    }

    internal async Task<Result<MoneyTransaction>> PostPayrollPaymentAsync(PayrollRun run, AccountRoute route,
        decimal amount, string reason, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        var batch = await PrepareAsync(run.BranchId, "Payroll.Pay", [route], token, run.EmployeeId);
        var paid = await db.PayrollPayments.Where(p => p.BranchId == run.BranchId && p.PayrollRunId == run.Id
                && !db.MoneyTransactions.Any(t => t.BranchId == p.BranchId && t.ReversalOfId == p.MoneyTransactionId))
            .SumAsync(p => (decimal?)p.Amount, token) ?? 0m;
        if (amount > run.NetPayable - paid)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("قيمة الدفعة تتجاوز باقي المرتب.", "payroll_payment_exceeds_remaining"));
        }

        var plan = FinanceRules.Movement(run.BranchId, batch.Target(route), -amount);
        var header = await WriteAsync(batch, plan, MoneyTransactionKind.PayrollPayment, reason, token, reference: run.Number);
        return Result<MoneyTransaction>.Success(header);
    }

    internal async Task<Result<MoneyTransaction>> ReversePayrollPaymentAsync(PayrollRun run, PayrollPayment payment,
        long? shiftId, string reason, CancellationToken token)
    {
        var original = await db.MoneyTransactions.AsNoTracking().SingleOrDefaultAsync(t =>
            t.BranchId == run.BranchId && t.Id == payment.MoneyTransactionId && t.Kind == MoneyTransactionKind.PayrollPayment, token);
        var entries = await db.MoneyEntries.AsNoTracking()
            .Where(e => e.BranchId == run.BranchId && e.TransactionId == payment.MoneyTransactionId)
            .Select(e => new PlannedEntry(e.AccountId, e.ShiftId, e.Role, e.SignedAmount, e.BalanceAfter)).ToListAsync(token);
        if (original is null || entries.Count != 1 || entries[0].Role != EntryRole.Payment || entries[0].SignedAmount != -payment.Amount)
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("قيد صرف المرتب الأصلي غير متسق.", "finance_original_inconsistent"));
        }

        var route = new AccountRoute(entries[0].AccountId, shiftId);
        var batch = await PrepareAsync(run.BranchId, "Payroll.ReversePayment", [route], token, run.EmployeeId);
        if (await db.MoneyTransactions.AnyAsync(t => t.BranchId == run.BranchId && t.ReversalOfId == original.Id, token))
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("تم عكس الدفعة بالفعل.", "payroll_payment_already_reversed"));
        }

        var plan = FinanceRules.Reverse(PostingPlan.FromRecordedEntries(run.BranchId, entries), batch.Target(route));
        var header = await WriteAsync(batch, plan, MoneyTransactionKind.Reversal, reason, token, original.Id, reference: original.Number);
        return Result<MoneyTransaction>.Success(header);
    }

    private async Task<LockedBatch> PrepareAsync(int branchId, string permission,
        AccountRoute[] routes, CancellationToken token, int? employeeId = null)
    {
        var transaction = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Posting requires the caller's transaction.");
        if (!actor.IsAuthenticated || actor.UserId is not int userId ||
            (!actor.HasAllBranchAccess && actor.BranchId != branchId))
        {
            throw new UnauthorizedAccessException();
        }

        var access = await permissions.GetAccessAsync(userId, token);
        if (access is not { IsActive: true, MustChangePassword: false } || !access.Has(permission))
        {
            throw new UnauthorizedAccessException();
        }

        var shiftRows = new Dictionary<long, ShiftSnapshot>();
        foreach (long id in routes.Select(r => r.ShiftId).OfType<long>().Distinct().Order())
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
            await shifts.AcquireAsync(id, token);
            var row = await db.Shifts.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id && s.BranchId == branchId, token);
            if (row is null || row.Status != ShiftStatus.Open || row.ClosedAtUtc.HasValue)
            {
                throw new InvalidOperationException("An open shift in the same branch is required.");
            }

            if (row.CashierId != userId && !access.Has("Cashbox.UseOtherDrawer"))
            {
                throw new UnauthorizedAccessException();
            }

            shiftRows.Add(id, new(id, branchId, row.TerminalId, true));
        }

        var activation = await db.FinanceActivations.AsNoTracking().SingleOrDefaultAsync(a => a.BranchId == branchId, token);
        if (activation is null || !await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, token))
        {
            throw new InvalidOperationException("Finance is not active for this branch.");
        }

        var employee = employeeId is int idToLock ? await locks.EmployeeAsync(idToLock, token) : null;
        var accounts = await locks.AccountsAsync(branchId, routes.Select(r => r.AccountId), token);
        var walletMethods = accounts.Values.Where(a => a.Kind == AccountKind.Wallet)
            .Select(a => a.PaymentMethodId ?? 0).Distinct().ToArray();
        if (walletMethods.Length > 0 && await db.PaymentMethods.CountAsync(m =>
            walletMethods.Contains(m.Id) && m.Kind == PaymentMethodKind.Wallet && m.IsActive, token) != walletMethods.Length)
        {
            throw new InvalidOperationException("Wallet method unavailable.");
        }

        var now = clock.UtcNow;
        if (now < activation.StartedAtUtc)
        {
            throw new InvalidOperationException("Posting predates activation.");
        }

        var accountIds = accounts.Keys.ToArray();
        var entries = db.MoneyEntries.AsNoTracking().Where(entry => entry.BranchId == branchId);
        var latest = await (
            from account in db.MoneyAccounts.AsNoTracking()
            where account.BranchId == branchId && accountIds.Contains(account.Id)
            let lastId = entries.Where(entry => entry.AccountId == account.Id)
                .OrderByDescending(entry => entry.Id).Select(entry => (long?)entry.Id).FirstOrDefault()
            join entry in entries on lastId equals (long?)entry.Id
            select new { account.Id, entry.CreatedAtUtc, entry.BalanceAfter })
            .ToDictionaryAsync(row => row.Id, token);

        foreach (var (id, account) in accounts)
        {
            var last = latest.GetValueOrDefault(id);
            if (last?.CreatedAtUtc > now || (last?.BalanceAfter ?? 0m) != account.Balance)
            {
                throw new InvalidOperationException("Account chronology or ledger balance mismatch.");
            }
        }

        return new(transaction.TransactionId, branchId, userId, now, accounts, shiftRows, employee);
    }

    private async Task<MoneyTransaction> WriteAsync(LockedBatch batch, PostingPlan plan,
        MoneyTransactionKind kind, string reason, CancellationToken token,
        long? reversalOfId = null, Expense? expenseToReverse = null, string? reference = null, ExpenseCategory? directCategory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > 300 || db.Database.CurrentTransaction?.TransactionId != batch.TransactionId)
        {
            throw new InvalidOperationException("Invalid reason or transaction scope.");
        }

        ExpenseCategory? category = directCategory;
        if (plan.FeeExpense > 0)
        {
            category = await db.ExpenseCategories.AsNoTracking().SingleAsync(c =>
                c.BranchId == batch.BranchId && c.SystemKind == ExpenseKind.TransferFee && c.IsActive, token);
        }

        var transaction = db.Database.CurrentTransaction!;
        const string checkpoint = "BeforeFinancePost";
        if (transaction.SupportsSavepoints)
        {
            await transaction.CreateSavepointAsync(checkpoint, token);
        }

        try
        {
            return await PersistAsync(batch, plan, kind, reason, category, reversalOfId, expenseToReverse, reference, token);
        }
        catch
        {
            // Restore the header, sequence and already flushed entries together, even on cancellation.
            // The failed scope must be discarded. Do not commit or reuse its tracked entities.
            if (transaction.SupportsSavepoints)
            {
                await transaction.RollbackToSavepointAsync(checkpoint, CancellationToken.None);
            }
            else
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
    }

    private async Task<MoneyTransaction> PersistAsync(LockedBatch batch, PostingPlan plan,
        MoneyTransactionKind kind, string reason, ExpenseCategory? category, long? reversalOfId, Expense? expenseToReverse,
        string? reference, CancellationToken token)
    {
        // All validation and balance locks precede the first sequence update.
        var number = await numbers.NextAsync(batch.BranchId, DocumentType.MoneyTransaction, token);
        var header = new MoneyTransaction
        {
            BranchId = batch.BranchId, ActorId = batch.UserId, OccurredAtUtc = batch.AtUtc,
            Number = number.Text, Kind = kind, Reason = reason.Trim(),
            ReversalOfId = reversalOfId, Reference = reference,
        };
        db.MoneyTransactions.Add(header);
        await db.SaveChangesAsync(token);

        int line = 0;
        var pending = new HashSet<long>();
        foreach (var item in plan.Entries)
        {
            // A fee can revisit an endpoint. Its ledger ID must follow the principal entry.
            if (!pending.Add(item.AccountId))
            {
                await db.SaveChangesAsync(token);
            }

            batch.Accounts[item.AccountId].Balance = item.BalanceAfter;
            db.MoneyEntries.Add(new MoneyEntry
            {
                BranchId = header.BranchId, TransactionId = header.Id, LineNo = ++line,
                AccountId = item.AccountId, ShiftId = item.ShiftId, Role = item.Role,
                SignedAmount = item.SignedAmount, BalanceAfter = item.BalanceAfter, CreatedAtUtc = header.OccurredAtUtc,
            });
        }

        if (category is not null)
        {
            bool direct = kind == MoneyTransactionKind.DirectExpense;
            db.Expenses.Add(new Expense
            {
                BranchId = header.BranchId, CategoryId = category.Id, CategoryNameSnapshot = category.Name,
                ExpenseKind = direct ? ExpenseKind.Direct : ExpenseKind.TransferFee,
                SignedAmount = direct ? -plan.Entries.Single().SignedAmount : plan.FeeExpense,
                CreatedById = header.ActorId, RecognizedAtUtc = header.OccurredAtUtc, MoneyTransactionId = header.Id,
                Notes = direct ? header.Reason : null,
            });
        }
        else if (expenseToReverse is not null)
        {
            db.Expenses.Add(new Expense
            {
                BranchId = header.BranchId, CategoryId = expenseToReverse.CategoryId,
                CategoryNameSnapshot = expenseToReverse.CategoryNameSnapshot, ExpenseKind = expenseToReverse.ExpenseKind,
                SignedAmount = -expenseToReverse.SignedAmount, CreatedById = header.ActorId, RecognizedAtUtc = header.OccurredAtUtc,
                MoneyTransactionId = header.Id, ReversalOfExpenseId = expenseToReverse.Id, Notes = header.Reason,
            });
        }

        activity.Add(new ActivityEntry(ActivityActions.FinancePosted, ActivityEntityTypes.MoneyTransaction,
            header.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(header.ActorId, header.BranchId),
            NewValues = new { header.Number, header.Kind, header.ReversalOfId, ReversalOfExpenseId = expenseToReverse?.Id, Lines = line, plan.FeeExpense },
            Reason = header.Reason,
        });
        await db.SaveChangesAsync(token);
        return header;
    }

    private sealed record LockedBatch(Guid TransactionId, int BranchId, int UserId, DateTime AtUtc,
        IReadOnlyDictionary<long, MoneyAccount> Accounts, IReadOnlyDictionary<long, ShiftSnapshot> Shifts, Employee? Employee)
    {
        public PostingTarget Target(AccountRoute route)
        {
            var a = Accounts[route.AccountId];
            return new(new(a.Id, a.BranchId, a.Kind, a.Balance, a.TerminalId, a.PaymentMethodId, a.WalletKey, a.IsActive),
                route.ShiftId is long id ? Shifts[id] : null);
        }
    }
}
