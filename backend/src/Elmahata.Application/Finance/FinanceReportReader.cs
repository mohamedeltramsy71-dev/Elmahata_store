using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class FinanceReportReader(IAppDbContext db, StockBranchResolver branches, ICurrentUser actor,
    PermissionService permissions, IBusinessCalendarProvider calendars)
{
    internal const int MaximumDocumentRows = 5000;
    private static readonly Error DocumentTooLarge = Error.Validation("التقرير يتجاوز ٥٠٠٠ سجل. ضيّق الفترة أو أضف فلتر قبل التصدير أو الطباعة.");

    public async Task<Result<FinanceMovementsReport>> MovementsAsync(FinanceMovementsQuery query, CancellationToken token,
        bool forDocument = false)
    {
        var range = await ResolveAsync(query, token);
        if (range.IsFailure)
        {
            return Result<FinanceMovementsReport>.Failure(range.Error);
        }

        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var report = await ReadMovementsAsync(query, range.Value, forDocument, token);
        await snapshot.CommitAsync(token);
        return report;
    }

    private async Task<Result<FinanceMovementsReport>> ReadMovementsAsync(FinanceMovementsQuery query, ReportRange range,
        bool forDocument, CancellationToken token)
    {
        var (branchId, from, to) = range;
        var access = actor.UserId is int userId ? await permissions.GetAccessAsync(userId, token) : null;
        var headers = db.MoneyTransactions.AsNoTracking().Where(t => t.BranchId == branchId
            && (from == null || t.OccurredAtUtc >= from) && (to == null || t.OccurredAtUtc < to)
            && (query.ActorId == null || t.ActorId == query.ActorId) && (query.Kind == null || t.Kind == query.Kind));
        if (access?.Has("Payroll.View") != true)
        {
            headers = headers.Where(t => t.Kind != MoneyTransactionKind.EmployeeAdvance && t.Kind != MoneyTransactionKind.PayrollPayment
                && !db.MoneyTransactions.Any(original => original.BranchId == branchId && original.Id == t.ReversalOfId
                    && (original.Kind == MoneyTransactionKind.EmployeeAdvance || original.Kind == MoneyTransactionKind.PayrollPayment)));
        }

        var rows = from entry in db.MoneyEntries.AsNoTracking()
                   join header in headers on new { entry.BranchId, Id = entry.TransactionId } equals new { header.BranchId, header.Id }
                   join account in db.MoneyAccounts.AsNoTracking() on new { entry.BranchId, Id = entry.AccountId }
                       equals new { account.BranchId, account.Id }
                   where (query.AccountId == null || entry.AccountId == query.AccountId)
                       && (query.AccountKind == null || account.Kind == query.AccountKind)
                       && (query.PaymentMethodId == null || account.PaymentMethodId == query.PaymentMethodId)
                   select new { entry, header, account };

        var totals = await rows.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(),
            Inflow = g.Sum(r => r.entry.SignedAmount > 0m ? r.entry.SignedAmount : 0m),
            Outflow = g.Sum(r => r.entry.SignedAmount < 0m ? -r.entry.SignedAmount : 0m),
            CarrierSettlementNet = g.Sum(r => r.header.Kind == MoneyTransactionKind.CarrierSettlement ? r.entry.SignedAmount : 0m),
        }).SingleOrDefaultAsync(token);
        if (forDocument && totals?.Count > MaximumDocumentRows)
        {
            return Result<FinanceMovementsReport>.Failure(DocumentTooLarge);
        }

        int pageNumber = forDocument ? 1 : query.Page;
        int pageSize = forDocument ? MaximumDocumentRows : query.PageSize;
        var page = await rows.OrderByDescending(r => r.header.OccurredAtUtc).ThenByDescending(r => r.entry.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(r => new FinanceMovementRow(r.entry.Id, r.header.Id, r.header.Number, r.header.ActorId, r.header.OccurredAtUtc,
                r.header.Kind, r.entry.Role, r.account.Id, r.account.Name, r.account.Kind, r.account.PaymentMethodId, r.entry.ShiftId,
                r.entry.SignedAmount, r.header.ReversalOfId, r.header.Reference, r.header.Reason,
                r.header.CustomerPaymentId, r.header.SupplierPaymentId,
                db.CarrierSettlements.Where(s => s.BranchId == branchId && s.MoneyTransactionId == r.header.Id)
                    .Select(s => (long?)s.Id).SingleOrDefault(),
                db.CarrierSettlements.Where(s => s.BranchId == branchId && s.MoneyTransactionId == r.header.Id)
                    .Select(s => s.Number).SingleOrDefault())).ToListAsync(token);
        decimal inflow = totals?.Inflow ?? 0m;
        decimal outflow = totals?.Outflow ?? 0m;
        return Result<FinanceMovementsReport>.Success(new(branchId, from, to, inflow, outflow, inflow - outflow,
            new PagedResult<FinanceMovementRow>(page, pageNumber, pageSize, totals?.Count ?? 0), totals?.CarrierSettlementNet ?? 0m));
    }

    public async Task<Result<FinanceCutoverReport>> CutoverAsync(FinanceCutoverQuery query, CancellationToken token,
        bool forDocument = false)
    {
        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var resolved = await ResolveAsync(query, token);
        if (resolved.IsFailure)
        {
            return Result<FinanceCutoverReport>.Failure(resolved.Error);
        }

        var (branchId, from, to) = resolved.Value;
        var activatedAt = await db.FinanceActivations.Where(a => a.BranchId == branchId)
            .Select(a => (DateTime?)a.StartedAtUtc).SingleOrDefaultAsync(token);
        int legacyPage = forDocument ? 1 : query.LegacyPage;
        int pageSize = forDocument ? MaximumDocumentRows : query.PageSize;

        var customers = db.CustomerPayments.AsNoTracking().Where(p => p.BranchId == branchId).Select(p => new
        {
            Source = LegacyFinanceSource.CustomerPayment, PaymentId = p.Id, p.Number, At = p.PostedAtUtc,
            Amount = p.Direction == CustomerPaymentDirection.Receipt ? p.Amount : -p.Amount,
            p.PaymentMethodId, MethodKind = p.PaymentMethodKindSnapshot, ShiftId = (long?)p.ShiftId,
        });
        var suppliers = db.SupplierPayments.AsNoTracking().Where(p => p.BranchId == branchId);
        var postings = suppliers.Select(p => new
        {
            Source = LegacyFinanceSource.SupplierPayment, PaymentId = p.Id, p.Number, At = p.PaidAtUtc,
            Amount = p.Direction == SupplierPaymentDirection.ToSupplier ? -p.Amount : p.Amount,
            p.PaymentMethodId, MethodKind = p.PaymentMethodKindSnapshot, p.ShiftId,
        });
        var reversals = suppliers.Where(p => p.Status == SupplierPaymentStatus.Voided && p.VoidedAtUtc.HasValue).Select(p => new
        {
            Source = LegacyFinanceSource.SupplierVoid, PaymentId = p.Id, p.Number, At = p.VoidedAtUtc!.Value,
            Amount = p.Direction == SupplierPaymentDirection.ToSupplier ? p.Amount : -p.Amount,
            p.PaymentMethodId, MethodKind = p.PaymentMethodKindSnapshot, ShiftId = (long?)null,
        });

        var legacy = customers.Concat(postings).Concat(reversals).Where(p => (activatedAt == null || p.At < activatedAt)
            && (from == null || p.At >= from) && (to == null || p.At < to));
        int count = await legacy.CountAsync(token);
        if (forDocument && count > MaximumDocumentRows)
        {
            return Result<FinanceCutoverReport>.Failure(DocumentTooLarge);
        }

        var historic = legacy.OrderByDescending(p => p.At).ThenByDescending(p => p.Source).ThenByDescending(p => p.PaymentId)
            .Skip((legacyPage - 1) * pageSize).Take(pageSize);
        var rows = await (from p in historic
                          select new LegacyFinanceMovement(p.Source, p.PaymentId, p.Number, p.At, p.Amount, p.PaymentMethodId,
                              p.MethodKind, p.ShiftId, p.MethodKind == PaymentMethodKind.Cash
                                  ? db.Shifts.Where(s => s.BranchId == branchId && s.Id == p.ShiftId)
                                      .Select(s => (int?)s.TerminalId).FirstOrDefault()
                                  : null)).ToListAsync(token);

        var ledger = new FinanceMovementsReport(branchId, from, to, 0m, 0m, 0m,
            new PagedResult<FinanceMovementRow>([], forDocument ? 1 : query.Page, pageSize, 0));
        decimal opening = 0m;
        if (activatedAt is DateTime start && (to == null || start < to))
        {
            var ledgerFrom = from is DateTime later && later > start ? later : start;
            var recorded = await ReadMovementsAsync(new FinanceMovementsQuery { Page = query.Page, PageSize = query.PageSize },
                new ReportRange(branchId, ledgerFrom, to), forDocument, token);
            if (recorded.IsFailure)
            {
                return Result<FinanceCutoverReport>.Failure(recorded.Error);
            }

            ledger = recorded.Value;
            opening = await (from entry in db.MoneyEntries
                             join header in db.MoneyTransactions on entry.TransactionId equals header.Id
                             where entry.BranchId == branchId && header.BranchId == branchId && header.Kind == MoneyTransactionKind.Opening
                                 && header.OccurredAtUtc >= ledgerFrom && (to == null || header.OccurredAtUtc < to)
                             select entry.SignedAmount).SumAsync(token);
        }

        await snapshot.CommitAsync(token);
        return Result<FinanceCutoverReport>.Success(new(branchId, from, to, activatedAt,
            new PagedResult<LegacyFinanceMovement>(rows, legacyPage, pageSize, count), opening, ledger.Inflow - opening, ledger));
    }

    public async Task<Result<EmployeeFinanceReport>> EmployeesAsync(EmployeeFinanceQuery query, CancellationToken token,
        bool forDocument = false)
    {
        var range = await ResolveAsync(query, token);
        if (range.IsFailure)
        {
            return Result<EmployeeFinanceReport>.Failure(range.Error);
        }

        var (branchId, from, to) = range.Value;
        var headers = db.MoneyTransactions.AsNoTracking().Where(t => t.BranchId == branchId);
        var advances = from header in headers
                       join advance in db.EmployeeAdvances.AsNoTracking()
                           on new { header.BranchId, Id = header.ReversalOfId ?? header.Id }
                           equals new { advance.BranchId, Id = advance.MoneyTransactionId }
                       select new
                       {
                           Kind = header.ReversalOfId == null ? EmployeeFinanceEvent.Advance : EmployeeFinanceEvent.AdvanceReversed,
                           DocumentId = advance.Id, TransactionId = (long?)header.Id, PayrollRunId = (long?)null,
                           advance.EmployeeId, header.ActorId, header.OccurredAtUtc, advance.Amount, AdvanceDeducted = 0m,
                       };
        var runs = db.PayrollRuns.AsNoTracking().Where(r => r.BranchId == branchId);
        var approvals = runs.Select(r => new
        {
            Kind = EmployeeFinanceEvent.PayrollApproved, DocumentId = r.Id, TransactionId = (long?)null, PayrollRunId = (long?)r.Id,
            r.EmployeeId, ActorId = r.ApprovedById, OccurredAtUtc = r.ApprovedAtUtc, Amount = r.GrossSalary, r.AdvanceDeducted,
        });
        var payments = from header in headers
                       join payment in db.PayrollPayments.AsNoTracking()
                           on new { header.BranchId, Id = header.ReversalOfId ?? header.Id }
                           equals new { payment.BranchId, Id = payment.MoneyTransactionId }
                       join run in runs on payment.PayrollRunId equals run.Id
                       select new
                       {
                           Kind = header.ReversalOfId == null ? EmployeeFinanceEvent.PayrollPayment : EmployeeFinanceEvent.PayrollPaymentReversed,
                           DocumentId = payment.Id, TransactionId = (long?)header.Id, PayrollRunId = (long?)run.Id,
                           run.EmployeeId, header.ActorId, header.OccurredAtUtc, payment.Amount, AdvanceDeducted = 0m,
                       };

        var events = advances.Concat(approvals).Concat(payments).Where(e =>
            (from == null || e.OccurredAtUtc >= from) && (to == null || e.OccurredAtUtc < to)
            && (query.EmployeeId == null || e.EmployeeId == query.EmployeeId) && (query.Kind == null || e.Kind == query.Kind));
        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var totals = await events.GroupBy(e => e.Kind).Select(g => new
        {
            Kind = g.Key, Count = g.Count(), Amount = g.Sum(e => e.Amount), Deducted = g.Sum(e => e.AdvanceDeducted),
        }).ToListAsync(token);
        int count = totals.Sum(g => g.Count);
        if (forDocument && count > MaximumDocumentRows)
        {
            return Result<EmployeeFinanceReport>.Failure(DocumentTooLarge);
        }

        int pageNumber = forDocument ? 1 : query.Page;
        int pageSize = forDocument ? MaximumDocumentRows : query.PageSize;
        var page = events.OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Kind)
            .ThenByDescending(e => e.DocumentId).Skip((pageNumber - 1) * pageSize).Take(pageSize);
        var entries = await (from item in page
                             join employee in db.Employees.AsNoTracking() on item.EmployeeId equals employee.Id
                             join user in db.Users.AsNoTracking() on employee.UserId equals user.Id
                             orderby item.OccurredAtUtc descending, item.Kind descending, item.DocumentId descending
                             select new EmployeeFinanceRow(item.Kind, item.DocumentId, item.TransactionId, item.PayrollRunId,
                                 item.EmployeeId, user.FullName, item.ActorId, item.OccurredAtUtc, item.Amount, item.AdvanceDeducted)).ToListAsync(token);
        await snapshot.CommitAsync(token);

        decimal Total(EmployeeFinanceEvent kind) => totals.SingleOrDefault(g => g.Kind == kind)?.Amount ?? 0m;
        var summary = new EmployeeFinanceTotals(Total(EmployeeFinanceEvent.Advance), Total(EmployeeFinanceEvent.AdvanceReversed),
            Total(EmployeeFinanceEvent.PayrollApproved), totals.Sum(g => g.Deducted), Total(EmployeeFinanceEvent.PayrollPayment),
            Total(EmployeeFinanceEvent.PayrollPaymentReversed));
        return Result<EmployeeFinanceReport>.Success(new(branchId, from, to, summary,
            new PagedResult<EmployeeFinanceRow>(entries, pageNumber, pageSize, count)));
    }

    private async Task<Result<ReportRange>> ResolveAsync(FinanceReportQuery query, CancellationToken token)
    {
        var from = query.FromUtc?.UtcDateTime;
        var to = query.ToUtcExclusive?.UtcDateTime;
        if (query.From.HasValue || query.To.HasValue || query.Period.HasValue || query.PeriodDate.HasValue)
        {
            if (from.HasValue || to.HasValue)
            {
                return Result<ReportRange>.Failure(FinanceReportPeriods.InvalidRange);
            }

            var calendar = await calendars.GetAsync(token);
            var local = FinanceReportPeriods.Resolve(calendar, query.From, query.To, query.Period, query.PeriodDate);
            if (local.IsFailure)
            {
                return Result<ReportRange>.Failure(local.Error);
            }

            from = local.Value.StartUtc;
            to = local.Value.EndUtc;
        }

        if (from.HasValue && to.HasValue && from >= to)
        {
            return Result<ReportRange>.Failure(Error.Validation("بداية الفترة يجب أن تسبق نهايتها."));
        }

        var branch = await branches.ResolveAsync(query.BranchId, token);
        return branch.IsSuccess ? Result<ReportRange>.Success(new(branch.Value, from, to)) : Result<ReportRange>.Failure(branch.Error);
    }

    private sealed record ReportRange(int BranchId, DateTime? FromUtc, DateTime? ToUtcExclusive);
}
