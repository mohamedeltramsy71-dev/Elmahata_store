using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Stock;
using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.ServiceProviders;

public sealed class ServiceReportReader(IAppDbContext db, ICurrentUser user, StockBranchResolver branches,
    IBusinessCalendarProvider calendars)
{
    internal const int ExportLimit = 5_000;
    private const int ReadLimit = 50_000;
    private static readonly Error TooLarge = Error.Validation("ضيّق الفلاتر أو اختر فترة أقصر.", "service_report_limit");

    public async Task<Result<ServiceProviderReport>> ReadAsync(ServiceReportQuery query, bool export, CancellationToken token)
    {
        if (query.AllBranches && (query.BranchId is not null || !user.HasAllBranchAccess))
            return Result<ServiceProviderReport>.Failure(query.BranchId is not null
                ? Error.Validation("اختر فرعًا واحدًا أو كل الفروع.")
                : Error.Forbidden("غير مصرح بعرض جميع الفروع."));
        int? branchId = null;
        if (!query.AllBranches)
        {
            var resolved = await branches.ResolveAsync(query.BranchId, token);
            if (resolved.IsFailure) return Result<ServiceProviderReport>.Failure(resolved.Error);
            branchId = resolved.Value;
        }

        var calendar = await calendars.GetAsync(token);
        var range = FinanceReportPeriods.Resolve(calendar, query.From, query.To, query.Period, query.PeriodDate);
        if (range.IsFailure) return Result<ServiceProviderReport>.Failure(range.Error);
        var first = calendar.GetBusinessDate(range.Value.StartUtc);
        var requestedLast = calendar.GetBusinessDate(range.Value.EndUtc.AddTicks(-1));
        var today = calendar.Today;
        var last = requestedLast < today ? requestedLast : today;
        var limit = export ? ExportLimit : ReadLimit;

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var machines = from machine in db.ServiceMachines.AsNoTracking()
                       join company in db.ServiceProviders.AsNoTracking()
                           on new { machine.BranchId, Id = machine.ProviderId } equals new { company.BranchId, company.Id }
                       join branch in db.Branches.AsNoTracking() on machine.BranchId equals branch.Id
                       where (branchId == null || machine.BranchId == branchId)
                           && (query.ProviderId == null || company.Id == query.ProviderId)
                           && (query.MachineId == null || machine.Id == query.MachineId)
                           && first <= last && machine.StartDate <= last && (machine.RetiredOn == null || machine.RetiredOn >= first)
                       select new MachineRange
                       {
                           BranchId = machine.BranchId, BranchName = branch.Name, ProviderId = company.Id, ProviderName = company.Name,
                           MachineId = machine.Id, MachineCode = machine.Code, MachineName = machine.DisplayName,
                           StartDate = machine.StartDate, InitialBalance = machine.InitialBalance, RetiredOn = machine.RetiredOn,
                       };
        var scopes = await machines.OrderBy(row => row.BranchId).ThenBy(row => row.ProviderName).ThenBy(row => row.ProviderId)
            .ThenBy(row => row.MachineCode).ThenBy(row => row.MachineId).Take(limit + 1).ToListAsync(token);
        if (scopes.Sum(row => (long)(row.End(last).DayNumber - row.Start(first).DayNumber + 1)) > limit)
            return Result<ServiceProviderReport>.Failure(TooLarge);

        var earliestPrevious = first.AddDays(-1);
        var closureRows = RelatedClosures(machines, earliestPrevious, last);
        var latest = await closureRows.Where(row => !db.ServiceDayClosures.Any(newer => newer.BranchId == row.BranchId
                && newer.MachineId == row.MachineId && newer.BusinessDate == row.BusinessDate && newer.Revision > row.Revision))
            .ToDictionaryAsync(row => (row.MachineId, row.BusinessDate), token);
        var topUpRows = RelatedTopUps(machines, first, last);
        var movements = await topUpRows.GroupBy(row => new { row.MachineId, row.BusinessDate })
            .Select(group => new
            {
                group.Key.MachineId, group.Key.BusinessDate,
                Added = group.Sum(row => row.SignedAmount > 0m ? row.SignedAmount : 0m),
                Reversed = group.Sum(row => row.SignedAmount < 0m ? -row.SignedAmount : 0m),
            }).ToDictionaryAsync(row => (row.MachineId, row.BusinessDate), token);

        var days = new List<ServiceReportDay>();
        foreach (var scope in scopes)
        {
            var end = scope.End(last).DayNumber;
            for (var number = scope.Start(first).DayNumber; number <= end; number++)
            {
                var date = DateOnly.FromDayNumber(number);
                latest.TryGetValue((scope.MachineId, date), out var closure);
                latest.TryGetValue((scope.MachineId, date.AddDays(-1)), out var previous);
                movements.TryGetValue((scope.MachineId, date), out var movement);
                var opening = closure?.OpeningBalance ?? (date == scope.StartDate ? scope.InitialBalance : previous?.ClosingBalance);
                var status = closure is not null ? ServiceDayStatus.Closed
                    : opening.HasValue ? ServiceDayStatus.Open : ServiceDayStatus.AwaitingPriorClose;
                var added = movement?.Added ?? 0m;
                var reversed = movement?.Reversed ?? 0m;
                days.Add(new ServiceReportDay(scope.BranchId, scope.ProviderId, scope.ProviderName, scope.MachineId,
                    scope.MachineCode, scope.MachineName, date, status, opening, added, reversed, added - reversed,
                    closure?.ClosingBalance, closure?.ConsumedAmount, closure?.Revision));
            }
        }

        // A day-status filter narrows the detail and audit rows without hiding missing days from the period totals.
        var visible = days.Where(row => query.Status == null || row.Status == query.Status).ToArray();
        var history = await ReadHistoryAsync(machines, scopes, topUpRows, first, last, query.Status,
            export ? 1 : query.HistoryPage, export ? ExportLimit : query.PageSize, limit, token);
        if (history is null) return Result<ServiceProviderReport>.Failure(TooLarge);

        var branchNames = scopes.GroupBy(row => row.BranchId).ToDictionary(group => group.Key, group => group.First().BranchName);
        var branchGroups = days.GroupBy(row => row.BranchId)
            .Select(group => new ServiceBranchReportGroup(group.Key, branchNames[group.Key], Summarize(group))).ToArray();
        var providerGroups = days.GroupBy(row => (row.BranchId, row.ProviderId, row.ProviderName))
            .Select(group => new ServiceProviderReportGroup(group.Key.BranchId,
                branchNames[group.Key.BranchId],
                group.Key.ProviderId, group.Key.ProviderName, Summarize(group))).ToArray();
        var machineGroups = days.GroupBy(row => (row.BranchId, row.ProviderId, row.MachineId, row.MachineCode, row.MachineName))
            .Select(group => new ServiceMachineReportGroup(group.Key.BranchId, group.Key.ProviderId,
                group.Key.MachineId, group.Key.MachineCode, group.Key.MachineName, Summarize(group))).ToArray();
        await transaction.CommitAsync(token);
        return Result<ServiceProviderReport>.Success(new ServiceProviderReport(branchId, query.AllBranches, query.ProviderId,
            query.MachineId, query.Status, first, requestedLast, today, Summarize(days), branchGroups, providerGroups, machineGroups,
            Page(visible, export ? 1 : query.Page, export ? ExportLimit : query.PageSize), history));
    }

    private IQueryable<ServiceDayClosureRevision> RelatedClosures(IQueryable<MachineRange> machines, DateOnly first, DateOnly last) =>
        from row in db.ServiceDayClosures.AsNoTracking()
        join machine in machines on new { row.BranchId, row.MachineId } equals new { machine.BranchId, machine.MachineId }
        where row.BusinessDate >= first && row.BusinessDate <= last
        select row;

    private IQueryable<ServiceTopUp> RelatedTopUps(IQueryable<MachineRange> machines, DateOnly first, DateOnly last) =>
        from row in db.ServiceTopUps.AsNoTracking()
        join machine in machines on new { row.BranchId, row.MachineId } equals new { machine.BranchId, machine.MachineId }
        where row.BusinessDate >= first && row.BusinessDate <= last
        select row;

    private async Task<PagedResult<ServiceReportHistory>?> ReadHistoryAsync(IQueryable<MachineRange> machines,
        IReadOnlyList<MachineRange> scopes, IQueryable<ServiceTopUp> topUpRows, DateOnly first, DateOnly last,
        ServiceDayStatus? status, int page, int size, int limit, CancellationToken token)
    {
        if (scopes.Count == 0) return new([], page, size, 0);
        var operations = db.ServiceOperations.AsNoTracking();
        var movements = from row in topUpRows
                        join operation in operations on new { row.BranchId, row.MachineId, Id = row.OperationRowId }
                            equals new { operation.BranchId, operation.MachineId, operation.Id }
                        join machine in machines on new { row.BranchId, row.MachineId } equals new { machine.BranchId, machine.MachineId }
                        select new
                        {
                            OperationRowId = operation.Id, operation.OperationId, row.BranchId, machine.ProviderId,
                            row.MachineId, machine.MachineCode, machine.StartDate, machine.RetiredOn,
                            row.BusinessDate, operation.Kind, operation.ActorId, operation.RecordedAtUtc, operation.Reference, operation.Reason,
                            TopUpId = (long?)row.Id, SignedAmount = (decimal?)row.SignedAmount, row.ReversalOfId,
                            ClosureId = (long?)null, Revision = (int?)null, SupersedesId = (long?)null,
                            OpeningBalance = (decimal?)null, NetTopUps = (decimal?)null,
                            ClosingBalance = (decimal?)null, ConsumedAmount = (decimal?)null,
                        };
        var closures = from row in RelatedClosures(machines, first, last)
                       join operation in operations on new { row.BranchId, row.MachineId, Id = row.OperationRowId }
                           equals new { operation.BranchId, operation.MachineId, operation.Id }
                       join machine in machines on new { row.BranchId, row.MachineId } equals new { machine.BranchId, machine.MachineId }
                       select new
                       {
                           OperationRowId = operation.Id, operation.OperationId, row.BranchId, machine.ProviderId,
                           row.MachineId, machine.MachineCode, machine.StartDate, machine.RetiredOn,
                           row.BusinessDate, operation.Kind, operation.ActorId, operation.RecordedAtUtc, operation.Reference, operation.Reason,
                           TopUpId = (long?)null, SignedAmount = (decimal?)null, ReversalOfId = (long?)null,
                           ClosureId = (long?)row.Id, Revision = (int?)row.Revision, row.SupersedesId,
                           OpeningBalance = (decimal?)row.OpeningBalance, NetTopUps = (decimal?)row.NetTopUps,
                           ClosingBalance = (decimal?)row.ClosingBalance, ConsumedAmount = (decimal?)row.ConsumedAmount,
                       };

        var history = movements.Concat(closures);
        // The limit applies to the entire period, including rows hidden by the day-status filter.
        if (await history.Take(limit + 1).CountAsync(token) > limit) return null;

        var visible = history.Where(row => row.BusinessDate >= row.StartDate &&
            (row.RetiredOn == null || row.BusinessDate <= row.RetiredOn));
        if (status is { } filter)
        {
            var revisions = db.ServiceDayClosures.AsNoTracking();
            visible = visible.Where(row =>
                (revisions.Any(day => day.BranchId == row.BranchId && day.MachineId == row.MachineId && day.BusinessDate == row.BusinessDate)
                    ? ServiceDayStatus.Closed
                    : row.BusinessDate == row.StartDate || revisions.Any(day => day.BranchId == row.BranchId &&
                        day.MachineId == row.MachineId && day.BusinessDate == row.BusinessDate.AddDays(-1))
                        ? ServiceDayStatus.Open
                        : ServiceDayStatus.AwaitingPriorClose) == filter);
        }

        int total = await visible.CountAsync(token);
        int offset = (page - 1) * size;
        if (offset >= total) return new([], page, size, total);

        var ordered = from row in visible
                      join machine in HistoryOrder(scopes) on row.MachineId equals machine.MachineId
                      orderby row.BranchId, machine.CodeRank, row.BusinessDate, row.OperationRowId, row.TopUpId, row.ClosureId
                      select row;
        var items = await ordered.Skip(offset).Take(size)
            .Select(row => new ServiceReportHistory(row.OperationRowId, row.OperationId, row.BranchId, row.ProviderId,
                row.MachineId, row.MachineCode, row.BusinessDate, row.Kind, row.ActorId, row.RecordedAtUtc,
                row.Reference, row.Reason, row.TopUpId, row.SignedAmount, row.ReversalOfId,
                row.ClosureId, row.Revision, row.SupersedesId, row.OpeningBalance, row.NetTopUps, row.ClosingBalance, row.ConsumedAmount))
            .ToArrayAsync(token);
        return new(items, page, size, total);
    }

    private IQueryable<ServiceReportMachineRank> HistoryOrder(IReadOnlyList<MachineRange> scopes)
    {
        // Use the report's existing .NET machine-code ordering independently of the database collation.
        var comparer = Comparer<string>.Default;
        string? previousCode = null;
        int rank = 0;
        var machines = new List<ServiceReportMachineRank>(scopes.Count);
        foreach (var machine in scopes.OrderBy(row => row.MachineCode, comparer))
        {
            if (comparer.Compare(previousCode, machine.MachineCode) != 0) rank++;
            machines.Add(new ServiceReportMachineRank { MachineId = machine.MachineId, CodeRank = rank });
            previousCode = machine.MachineCode;
        }

        return db.ServiceReportMachineRanks(machines);
    }

    private static ServiceReportTotals Summarize(IEnumerable<ServiceReportDay> source)
    {
        var rows = source.ToArray();
        var closed = rows.Count(row => row.ConsumedAmount.HasValue);
        var confirmed = rows.Sum(row => row.ConsumedAmount ?? 0m);
        var machines = rows.GroupBy(row => row.MachineId).ToArray();
        var opening = machines.Select(group => group.MinBy(row => row.BusinessDate)!.OpeningBalance).ToArray();
        var closing = machines.Select(group => group.MaxBy(row => row.BusinessDate)!.ClosingBalance).ToArray();
        return new ServiceReportTotals(rows.Length, closed, rows.Sum(row => row.TopUps), rows.Sum(row => row.Reversals),
            rows.Sum(row => row.NetTopUps), confirmed, rows.Length != 0 && rows.Length == closed ? confirmed : null,
            opening.Length != 0 && opening.All(value => value.HasValue) ? opening.Sum() : null,
            closing.Length != 0 && closing.All(value => value.HasValue) ? closing.Sum() : null);
    }

    private static PagedResult<T> Page<T>(T[] items, int page, int size) =>
        new(items.Skip((page - 1) * size).Take(size).ToArray(), page, size, items.Length);

    private sealed class MachineRange
    {
        public int BranchId { get; init; }
        public string BranchName { get; init; } = string.Empty;
        public long ProviderId { get; init; }
        public string ProviderName { get; init; } = string.Empty;
        public long MachineId { get; init; }
        public string MachineCode { get; init; } = string.Empty;
        public string MachineName { get; init; } = string.Empty;
        public DateOnly StartDate { get; init; }
        public decimal InitialBalance { get; init; }
        public DateOnly? RetiredOn { get; init; }

        public DateOnly Start(DateOnly first) => StartDate > first ? StartDate : first;
        public DateOnly End(DateOnly last) => RetiredOn is { } retired && retired < last ? retired : last;
    }
}
