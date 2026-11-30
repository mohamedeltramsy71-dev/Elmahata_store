using Elmahata.API.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Controllers;

public sealed class AppController : ApiControllerBase
{
    private readonly ClientVersionSettings _settings;

    public AppController(IOptions<ClientVersionSettings> settings)
    {
        _settings = settings.Value;
    }

    /// <summary>Open to every client, so an old one can find out which version it needs.</summary>
    [HttpGet("info")]
    [AllowAnonymous]
    [AllowAnyClientVersion]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public ActionResult<AppInfoResponse> Info() =>
        new AppInfoResponse(ServerVersion.Current, _settings.MinClientVersion);
}
