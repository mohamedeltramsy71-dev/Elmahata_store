using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreAuthController(CustomerAccounts accounts, CustomerSessions sessions) : ApiControllerBase
{
    private const string Path = "/api/v1/store/auth";
    private const string CookieName = "elmahata_store_refresh";

    [HttpPost("~" + Path + "/signup-proof")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> SignupProof(CustomerSignupRequest request, CancellationToken token)
    {
        try
        {
            var result = await accounts.BeginSignupAsync(request, token);
            return result.IsSuccess ? Accepted() : result.Error.ToResponse();
        }
        catch (CustomerProofUnavailableException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpPost("~" + Path + "/register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<CustomerAccessResponse>> Register(CustomerRegistration request, CancellationToken token) =>
        Issue(await accounts.RegisterAsync(request, token));

    [HttpPost("~" + Path + "/login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<CustomerAccessResponse>> Login(CustomerLogin request, CancellationToken token) =>
        Issue(await accounts.LoginAsync(request, token));

    [HttpPost("~" + Path + "/google")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<CustomerAccessResponse>> Google(GoogleLogin request, CancellationToken token) =>
        Issue(await accounts.GoogleAsync(request.Token, token));

    [HttpPost("~" + Path + "/link-google")]
    [CustomerSessionRequired]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> LinkGoogle(GoogleLogin request, CancellationToken token)
    {
        var result = await accounts.LinkGoogleAsync(CustomerSessionAuthentication.AccountId(User), request.Token, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost("~" + Path + "/forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> ForgotPassword(CustomerForgotPassword request, CancellationToken token)
    {
        try
        {
            await accounts.ForgotAsync(request.Email, token);
        }
        catch (CustomerProofUnavailableException)
        {
            // Keep the response identical whether an account exists or delivery failed.
        }

        return Accepted();
    }

    [HttpPost("~" + Path + "/reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> ResetPassword(CustomerResetPassword request, CancellationToken token)
    {
        var result = await accounts.ResetAsync(request, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost("~" + Path + "/refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<ActionResult<CustomerAccessResponse>> Refresh(CancellationToken token)
    {
        var secret = RefreshSecret();
        if (secret is null)
        {
            return Unauthorized();
        }

        var result = await sessions.RefreshAsync(secret, token);
        if (result.IsFailure)
        {
            Response.Cookies.Delete(CookieName, Cookie());
        }

        return Issue(result);
    }

    [HttpPost("~" + Path + "/logout")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<IActionResult> Logout(CancellationToken token)
    {
        if (RefreshSecret() is { } secret)
        {
            await sessions.LogOutAsync(secret, token);
            Response.Cookies.Delete(CookieName, Cookie());
        }

        return NoContent();
    }

    private string? RefreshSecret() => RefreshCookie.IsWebClient(Request) &&
        Request.Cookies[CookieName] is { Length: > 0 and <= 128 } token ? token : null;

    private ActionResult<CustomerAccessResponse> Issue(Result<CustomerSession> result)
    {
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        var session = result.Value;
        var options = Cookie();
        options.Expires = new DateTimeOffset(session.RefreshExpiresAtUtc);
        Response.Cookies.Append(CookieName, session.RefreshToken, options);
        return new CustomerAccessResponse(session.AccessToken, session.AccessExpiresAtUtc);
    }

    private static CookieOptions Cookie() => new()
    {
        Path = Path, HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, IsEssential = true,
    };
}

public sealed record CustomerAccessResponse(string AccessToken, DateTime AccessExpiresAtUtc);
