using Elmahata.API.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.IntegrationTests.Support;

/// <summary>One endpoint for every way of protecting an endpoint.</summary>
[ApiController]
[Route("test")]
public sealed class AccessProbeController : ControllerBase
{
    [HttpGet("public")]
    [AllowAnonymous]
    public IActionResult Public() => Ok();

    [HttpGet("unmarked")]
    public IActionResult Unmarked() => Ok();

    [HttpGet("before-password-change")]
    [AllowBeforePasswordChange]
    public IActionResult BeforePasswordChange() => Ok();

    [HttpGet("sell")]
    [HasPermission("Sales.Create")]
    public IActionResult Sell() => Ok();

    [HttpGet("manage-users")]
    [HasPermission("Users.Manage")]
    public IActionResult ManageUsers() => Ok();
}
