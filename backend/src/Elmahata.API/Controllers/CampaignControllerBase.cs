using Elmahata.API.Common;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class CampaignControllerBase : ApiControllerBase
{
    protected async Task<ActionResult<T>> RespondAsync<T>(Task<Result<T>> operation, bool created = false) where T : notnull
    {
        var result = await operation;
        if (result.IsFailure) return result.Error.ToResponse();
        return created ? StatusCode(StatusCodes.Status201Created, result.Value) : Ok(result.Value);
    }
}
