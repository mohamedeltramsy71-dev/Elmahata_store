using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Records are only read here. Nothing adds, changes or deletes them through the API.</summary>
[HasPermission("ActivityLogs.View")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ActivityLogsController : ApiControllerBase
{
    private readonly ActivityLogService _logs;

    public ActivityLogsController(ActivityLogService logs)
    {
        _logs = logs;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<ActivityLogItem>>> List(
        [FromQuery] ActivityLogQuery query,
        CancellationToken cancellationToken) =>
        await _logs.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    public async Task<ActionResult<ActivityLogItem>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _logs.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
