using System.Globalization;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shifts;

/// <summary>Reads shifts. The owner sees every shift, and staff only see their own.</summary>
public sealed class ShiftReader
{
    private static readonly JsonSerializerOptions RecordedValues = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _context;
    private readonly ICurrentUser _currentUser;

    public ShiftReader(IAppDbContext context, ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    /// <summary>One page of the matching shifts, the newest first.</summary>
    public async Task<PagedResult<ShiftListItem>> ListAsync(
        ShiftListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var isOwner = await IsOwnerAsync(cancellationToken);
        var shifts = Filter(Visible(isOwner), query);
        var totalCount = await shifts.CountAsync(cancellationToken);
        var items = await shifts
            .OrderByDescending(shift => shift.OpenedAtUtc)
            .ThenByDescending(shift => shift.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(shift => new ShiftListItem(
                shift.Id,
                shift.BranchId,
                shift.TerminalId,
                shift.Terminal.Name,
                shift.CashierId,
                shift.Cashier.FullName,
                shift.Status,
                shift.OpenedAtUtc,
                shift.OpeningCash,
                shift.ClosedAtUtc,
                shift.ExpectedCash,
                shift.ActualCash,
                shift.Difference))
            .ToListAsync(cancellationToken);

        return new PagedResult<ShiftListItem>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<ShiftDetails>> GetAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        var isOwner = await IsOwnerAsync(cancellationToken);
        var shift = await ReadAsync(
            Visible(isOwner).Where(item => item.Id == id),
            isOwner,
            cancellationToken);

        return shift is null
            ? Result<ShiftDetails>.Failure(ShiftErrors.NotFound)
            : Result<ShiftDetails>.Success(shift);
    }

    /// <summary>The open shift of the current user.</summary>
    public async Task<Result<ShiftDetails>> GetCurrentAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        var isOwner = await IsOwnerAsync(cancellationToken);
        var shift = await ReadAsync(
            _context.Shifts
                .AsNoTracking()
                .Where(item => item.CashierId == userId && item.Status == ShiftStatus.Open),
            isOwner,
            cancellationToken);

        return shift is null
            ? Result<ShiftDetails>.Failure(ShiftErrors.NoOpenShift)
            : Result<ShiftDetails>.Success(shift);
    }

    /// <summary>
    /// The shift a cashier has open on a terminal, or null. A sale made in the shop
    /// belongs to it, and is refused without it.
    /// </summary>
    public Task<long?> GetOpenShiftIdAsync(
        int cashierId,
        int terminalId,
        CancellationToken cancellationToken = default) =>
        _context.Shifts
            .Where(shift => shift.CashierId == cashierId
                && shift.TerminalId == terminalId
                && shift.Status == ShiftStatus.Open)
            .Select(shift => (long?)shift.Id)
            .SingleOrDefaultAsync(cancellationToken);

    private static IQueryable<Shift> Filter(IQueryable<Shift> shifts, ShiftListQuery query)
    {
        if (query.From is DateTime from)
        {
            shifts = shifts.Where(shift => shift.OpenedAtUtc >= from);
        }

        if (query.To is DateTime to)
        {
            shifts = shifts.Where(shift => shift.OpenedAtUtc < to);
        }

        if (query.BranchId is int branchId)
        {
            shifts = shifts.Where(shift => shift.BranchId == branchId);
        }

        if (query.TerminalId is int terminalId)
        {
            shifts = shifts.Where(shift => shift.TerminalId == terminalId);
        }

        if (query.CashierId is int cashierId)
        {
            shifts = shifts.Where(shift => shift.CashierId == cashierId);
        }

        if (query.Status is ShiftStatus status)
        {
            shifts = shifts.Where(shift => shift.Status == status);
        }

        return shifts;
    }

    private IQueryable<Shift> Visible(bool isOwner)
    {
        var shifts = _context.Shifts.AsNoTracking();

        if (isOwner)
        {
            return shifts;
        }

        var userId = _currentUser.UserId;

        return shifts.Where(shift => shift.CashierId == userId);
    }

    private Task<bool> IsOwnerAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        return _context.Users.AnyAsync(
            user => user.Id == userId && user.UserType == UserType.Owner,
            cancellationToken);
    }

    private async Task<ShiftDetails?> ReadAsync(
        IQueryable<Shift> shifts,
        bool withAttempts,
        CancellationToken cancellationToken)
    {
        var details = await shifts
            .Select(shift => new ShiftDetails(
                shift.Id,
                shift.BranchId,
                shift.TerminalId,
                shift.Terminal.Name,
                shift.CashierId,
                shift.Cashier.FullName,
                shift.Status,
                shift.OpenedAtUtc,
                shift.OpeningCash,
                shift.ClosedAtUtc,
                shift.ClosedById,
                shift.ClosedBy == null ? null : shift.ClosedBy.FullName,
                shift.ExpectedCash,
                shift.ActualCash,
                shift.Difference,
                shift.Notes))
            .SingleOrDefaultAsync(cancellationToken);

        if (details is null || !withAttempts)
        {
            return details;
        }

        return details with { CloseAttempts = await ReadAttemptsAsync(details.Id, cancellationToken) };
    }

    // The attempts are kept in the activity log, which can only be added to.
    private async Task<IReadOnlyList<ShiftCloseAttempt>> ReadAttemptsAsync(
        long shiftId,
        CancellationToken cancellationToken)
    {
        var entityId = shiftId.ToString(CultureInfo.InvariantCulture);
        var records = await _context.ActivityLogs
            .AsNoTracking()
            .Where(log => log.EntityType == ActivityEntityTypes.Shift
                && log.EntityId == entityId
                && (log.Action == ActivityActions.ShiftCloseRejected
                    || log.Action == ActivityActions.ShiftClosed))
            .OrderBy(log => log.CreatedAtUtc)
            .ThenBy(log => log.Id)
            .Select(log => new
            {
                log.CreatedAtUtc,
                log.UserId,
                UserName = log.User == null ? null : log.User.FullName,
                log.Action,
                log.NewValues,
            })
            .ToListAsync(cancellationToken);

        return records
            .Select(record =>
            {
                var count = JsonSerializer.Deserialize<ShiftCount>(record.NewValues!, RecordedValues)!;

                return new ShiftCloseAttempt(
                    record.CreatedAtUtc,
                    record.UserId,
                    record.UserName,
                    count.ActualCash,
                    count.ExpectedCash,
                    count.Difference,
                    count.Notes,
                    record.Action == ActivityActions.ShiftClosed);
            })
            .ToList();
    }
}
