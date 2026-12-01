using Elmahata.Application.Abstractions;

namespace Elmahata.API.Activity;

/// <summary>The address of the client, as seen after any known proxy.</summary>
public sealed class HttpRequestOrigin : IRequestOrigin
{
    private readonly IHttpContextAccessor _accessor;

    public HttpRequestOrigin(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
