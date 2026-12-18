using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Customers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Customers;

public sealed class CustomerStatementQuery : CustomerPageQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }
}

public sealed record CustomerStatementItem(
    long Id,
    int BranchId,
    CustomerEntryKind Kind,
    decimal SignedAmount,
    decimal BranchBalanceAfter,
    DateTime OccurredAtUtc,
    int CreatedById,
    long? SaleInvoiceId,
    long? SaleReturnId,
    long? PaymentId,
    long? CancellationId,
    long? ReversalOfEntryId,
    long? ShippingEffectId = null);

public sealed record CustomerStatement(
    int CustomerId,
    string CustomerName,
    int? BranchId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal OpeningBalance,
    decimal ClosingBalance,
    decimal CurrentBalance,
    PagedResult<CustomerStatementItem> Entries);

public sealed class CustomerStatementReader
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUser _user;
    private readonly IBusinessCalendarProvider _calendars;
    private readonly StockBranchResolver _branches;

    public CustomerStatementReader(
        IAppDbContext context, ICurrentUser user, IBusinessCalendarProvider calendars, StockBranchResolver branches)
    {
        _context = context;
        _user = user;
        _calendars = calendars;
        _branches = branches;
    }

    public async Task<Result<CustomerStatement>> GetAsync(
        int id, CustomerStatementQuery query, CancellationToken cancellationToken)
    {
        if (OutsideCalendar(query.FromDate) || OutsideCalendar(query.ToDate) || query.FromDate > query.ToDate)
        {
            return Result<CustomerStatement>.Failure(Error.Validation("راجع بداية ونهاية فترة كشف الحساب."));
        }

        int? branchId = query.BranchId;
        if (branchId.HasValue || !_user.HasAllBranchAccess)
        {
            var branch = await _branches.ResolveAsync(branchId, cancellationToken);
            if (branch.IsFailure)
            {
                return Result<CustomerStatement>.Failure(branch.Error);
            }

            branchId = branch.Value;
        }

        var customer = await _context.Customers.AsNoTracking().Where(item => item.Id == id)
            .Select(item => item.FullName).SingleOrDefaultAsync(cancellationToken);
        if (customer is null)
        {
            return Result<CustomerStatement>.Failure(Error.NotFound("العميل غير موجود."));
        }

        var calendar = await _calendars.GetAsync(cancellationToken);
        DateTime? from = query.FromDate is { } first ? calendar.GetDayRange(first).StartUtc : null;
        DateTime? until = query.ToDate is { } last ? calendar.GetDayRange(last).EndUtc : null;

        // Keep the period totals and the requested page on the same committed ledger.
        await using var transaction = await _context.BeginConsistentReadAsync(cancellationToken);
        var entries = _context.CustomerEntries.AsNoTracking().Where(entry =>
            entry.CustomerId == id && (branchId == null || entry.BranchId == branchId));

        var totals = await entries.GroupBy(_ => 1).Select(group => new
        {
            Opening = group.Sum(entry => from != null && entry.OccurredAtUtc < from ? entry.SignedAmount : 0m),
            Closing = group.Sum(entry => until == null || entry.OccurredAtUtc < until ? entry.SignedAmount : 0m),
            Current = group.Sum(entry => entry.SignedAmount),
        }).SingleOrDefaultAsync(cancellationToken);

        var period = entries.Where(entry => (from == null || entry.OccurredAtUtc >= from)
            && (until == null || entry.OccurredAtUtc < until));
        int count = await period.CountAsync(cancellationToken);
        var items = await period.OrderBy(entry => entry.OccurredAtUtc).ThenBy(entry => entry.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(entry => new CustomerStatementItem(
                entry.Id, entry.BranchId, entry.Kind, entry.SignedAmount, entry.BalanceAfter,
                entry.OccurredAtUtc, entry.CreatedById, entry.SaleInvoiceId, entry.SaleReturnId,
                entry.PaymentId, entry.CancellationId, entry.ReversalOfEntryId, entry.ShippingEffectId))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return Result<CustomerStatement>.Success(new(
            id, customer, branchId, query.FromDate, query.ToDate,
            totals?.Opening ?? 0m, totals?.Closing ?? 0m, totals?.Current ?? 0m,
            new PagedResult<CustomerStatementItem>(items, query.Page, query.PageSize, count)));
    }

    private static bool OutsideCalendar(DateOnly? day) => day == DateOnly.MinValue || day == DateOnly.MaxValue;
}
