using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>
/// The base of every controller. The version is written by hand in the route,
/// and a breaking change gets a new version next to this one.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public abstract class ApiControllerBase : ControllerBase
{
}
