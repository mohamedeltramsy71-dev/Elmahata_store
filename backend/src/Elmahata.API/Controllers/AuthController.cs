using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Authentication;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController : ApiControllerBase
{
    private readonly AuthService _auth;
    private readonly ProfileService _profiles;

    public AuthController(AuthService auth, ProfileService profiles)
    {
        _auth = auth;
        _profiles = profiles;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<AuthResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _auth.LoginAsync(
            request.UserName,
            request.Password,
            Client(request.DeviceName ?? UserAgent()),
            cancellationToken);

        return Session(result);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<ActionResult<AuthResponse>> Refresh(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest? request,
        CancellationToken cancellationToken)
    {
        var refreshToken = ReadRefreshToken(request);
        var result = refreshToken is null
            ? Result<AuthTokens>.Failure(AuthErrors.InvalidRefreshToken)
            : await _auth.RefreshAsync(refreshToken, Client(deviceName: null), cancellationToken);

        if (result.IsFailure && RefreshCookie.IsWebClient(Request))
        {
            RefreshCookie.Delete(Response);
        }

        return Session(result);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest? request,
        CancellationToken cancellationToken)
    {
        if (ReadRefreshToken(request) is { } refreshToken)
        {
            var result = await _auth.LogoutAsync(refreshToken, cancellationToken);

            if (result.IsFailure)
            {
                return result.Error.ToResponse();
            }
        }

        if (RefreshCookie.IsWebClient(Request))
        {
            RefreshCookie.Delete(Response);
        }

        return NoContent();
    }

    [HttpPost("change-password")]
    [AllowBeforePasswordChange]
    public async Task<ActionResult<AuthResponse>> ChangePassword(
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _auth.ChangePasswordAsync(
            request.CurrentPassword,
            request.NewPassword,
            Client(request.DeviceName ?? UserAgent()),
            cancellationToken);

        return Session(result);
    }

    [HttpGet("me")]
    [AllowBeforePasswordChange]
    public async Task<ActionResult<UserProfile>> Me(CancellationToken cancellationToken)
    {
        var result = await _profiles.GetCurrentAsync(cancellationToken);

        return result.IsFailure ? result.Error.ToResponse() : result.Value;
    }

    // The website uses only the cookie and other clients only the body, never both.
    private string? ReadRefreshToken(RefreshTokenRequest? request)
    {
        var token = RefreshCookie.IsWebClient(Request)
            ? Request.Cookies[RefreshCookie.Name]
            : request?.RefreshToken;

        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    private ActionResult<AuthResponse> Session(Result<AuthTokens> result)
    {
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        var tokens = result.Value;
        var isWebClient = RefreshCookie.IsWebClient(Request);

        if (isWebClient)
        {
            RefreshCookie.Write(Response, tokens.RefreshToken, tokens.RefreshTokenExpiresAtUtc);
        }

        return AuthResponse.From(tokens, includeRefreshToken: !isWebClient);
    }

    private ClientInfo Client(string? deviceName) =>
        new(HttpContext.Connection.RemoteIpAddress?.ToString(), deviceName);

    private string? UserAgent()
    {
        var userAgent = Request.Headers.UserAgent.ToString();

        return userAgent.Length == 0 ? null : userAgent;
    }
}
