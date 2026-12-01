using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Activity;

/// <summary>Reads the activity log. The branch filter of the context applies here too.</summary>
public sealed class ActivityLogService
{
    private readonly IAppDbContext _context;

    public ActivityLogService(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>One page of the matching records, the newest first.</summary>
    public async Task<PagedResult<ActivityLogItem>> ListAsync(
        ActivityLogQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var logs = Filter(_context.ActivityLogs.AsNoTracking(), query);
        var totalCount = await logs.CountAsync(cancellationToken);
        var page = logs
            .OrderByDescending(log => log.CreatedAtUtc)
            .ThenByDescending(log => log.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize);
        var rows = await Read(page, query.IncludeValues).ToListAsync(cancellationToken);

        return new PagedResult<ActivityLogItem>(
            rows.Select(ToItem).ToList(),
            query.Page,
            query.PageSize,
            totalCount);
    }

    public async Task<Result<ActivityLogItem>> GetAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        var logs = _context.ActivityLogs.AsNoTracking().Where(log => log.Id == id);
        var row = await Read(logs, includeValues: true).SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? Result<ActivityLogItem>.Failure(Error.NotFound("سجل النشاط غير موجود."))
            : Result<ActivityLogItem>.Success(ToItem(row));
    }

    private static IQueryable<ActivityLog> Filter(IQueryable<ActivityLog> logs, ActivityLogQuery query)
    {
        if (query.From is DateTime from)
        {
            logs = logs.Where(log => log.CreatedAtUtc >= from);
        }

        if (query.To is DateTime to)
        {
            logs = logs.Where(log => log.CreatedAtUtc < to);
        }

        if (query.UserId is int userId)
        {
            logs = logs.Where(log => log.UserId == userId);
        }

        if (query.Action is string action)
        {
            logs = logs.Where(log => log.Action == action);
        }

        if (query.EntityType is string entityType)
        {
            logs = logs.Where(log => log.EntityType == entityType);
        }

        if (query.EntityId is string entityId)
        {
            logs = logs.Where(log => log.EntityId == entityId);
        }

        if (query.BranchId is int branchId)
        {
            logs = logs.Where(log => log.BranchId == branchId);
        }

        return logs;
    }

    // The values can be long, so they are read from the database only when they are returned.
    private static IQueryable<Row> Read(IQueryable<ActivityLog> logs, bool includeValues) =>
        logs.Select(log => new Row
        {
            Id = log.Id,
            CreatedAtUtc = log.CreatedAtUtc,
            UserId = log.UserId,
            UserFullName = log.User != null ? log.User.FullName : null,
            BranchId = log.BranchId,
            TerminalId = log.TerminalId,
            Action = log.Action,
            EntityType = log.EntityType,
            EntityId = log.EntityId,
            Reason = log.Reason,
            IpAddress = log.IpAddress,
            OldValues = includeValues ? log.OldValues : null,
            NewValues = includeValues ? log.NewValues : null,
        });

    private static ActivityLogItem ToItem(Row row) =>
        new(
            row.Id,
            row.CreatedAtUtc,
            row.UserId,
            row.UserFullName,
            row.BranchId,
            row.TerminalId,
            row.Action,
            row.EntityType,
            row.EntityId,
            row.Reason,
            row.IpAddress)
        {
            OldValues = Parse(row.OldValues),
            NewValues = Parse(row.NewValues),
        };

    // Returned as JSON, not as a string that holds JSON.
    private static JsonElement? Parse(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<JsonElement>(json);

    private sealed class Row
    {
        public long Id { get; init; }

        public DateTime CreatedAtUtc { get; init; }

        public int? UserId { get; init; }

        public string? UserFullName { get; init; }

        public int? BranchId { get; init; }

        public int? TerminalId { get; init; }

        public string Action { get; init; } = string.Empty;

        public string EntityType { get; init; } = string.Empty;

        public string? EntityId { get; init; }

        public string? Reason { get; init; }

        public string? IpAddress { get; init; }

        public string? OldValues { get; init; }

        public string? NewValues { get; init; }
    }
}
