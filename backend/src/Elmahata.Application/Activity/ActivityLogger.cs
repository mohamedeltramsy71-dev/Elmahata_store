using Elmahata.Application.Abstractions;
using Elmahata.Domain.Activity;

namespace Elmahata.Application.Activity;

public sealed class ActivityLogger : IActivityLogger
{
    private const int MaxIpAddressLength = 45;

    private readonly IAppDbContext _context;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IRequestOrigin _origin;

    public ActivityLogger(
        IAppDbContext context,
        IClock clock,
        ICurrentUser currentUser,
        IRequestOrigin origin)
    {
        _context = context;
        _clock = clock;
        _currentUser = currentUser;
        _origin = origin;
    }

    public void Add(ActivityEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var actor = entry.Actor ?? new ActivityActor(_currentUser.UserId, _currentUser.BranchId);
        var address = _origin.IpAddress;

        _context.ActivityLogs.Add(new ActivityLog
        {
            CreatedAtUtc = _clock.UtcNow,
            UserId = actor.UserId,
            BranchId = actor.BranchId,
            Action = entry.Action,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            OldValues = ActivityValues.Serialize(entry.OldValues),
            NewValues = ActivityValues.Serialize(entry.NewValues),
            Reason = entry.Reason,
            IpAddress = address?.Length > MaxIpAddressLength ? address[..MaxIpAddressLength] : address,
        });
    }
}
