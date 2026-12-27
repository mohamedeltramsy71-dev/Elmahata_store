using System.Net;
using System.Net.Sockets;

namespace Elmahata.Infrastructure.Security;

/// <summary>Direct HTTPS egress to public addresses; resolve once and connect to the validated address.</summary>
public static class OutboundNetworkPolicy
{
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        MaxResponseHeadersLength = 16,
        MaxResponseDrainSize = 0,
        ConnectCallback = ConnectAsync,
    };

    public static bool IsAllowedHost(Uri endpoint, string? allowedHost) =>
        endpoint.IsAbsoluteUri && endpoint.Scheme == Uri.UriSchemeHttps && endpoint.Port == 443 &&
        endpoint.HostNameType == UriHostNameType.Dns &&
        allowedHost is { Length: > 0 } && allowedHost.Contains('.') && !allowedHost.EndsWith('.') &&
        string.Equals(endpoint.IdnHost, allowedHost, StringComparison.OrdinalIgnoreCase);

    public static bool ArePublicAddresses(IReadOnlyCollection<IPAddress> addresses) =>
        addresses.Count > 0 && addresses.All(IsPublicAddress);

    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var a = bytes[0];
            var b = bytes[1];
            var c = bytes[2];
            return a is > 0 and < 224 && a != 10 && a != 127 &&
                !(a == 100 && b is >= 64 and <= 127) &&
                !(a == 169 && b == 254) && !(a == 172 && b is >= 16 and <= 31) &&
                !(a == 192 && (b == 168 || (b == 0 && c is 0 or 2) || (b == 88 && c == 99))) &&
                !(a == 198 && (b is 18 or 19 || (b == 51 && c == 100))) &&
                !(a == 203 && b == 0 && c == 113) &&
                !address.Equals(IPAddress.Parse("168.63.129.16"));
        }

        // Permit global unicast only, excluding reserved, documentation and transition ranges.
        return address.AddressFamily == AddressFamily.InterNetworkV6 &&
            address.ScopeId == 0 && (bytes[0] & 0xe0) == 0x20 &&
            !(bytes[0] == 0x20 && bytes[1] == 0x01 &&
                (bytes[2] <= 1 || (bytes[2] == 0x0d && bytes[3] == 0xb8))) &&
            !(bytes[0] == 0x20 && bytes[1] == 0x02) &&
            !(bytes[0] == 0x3f && bytes[1] == 0xff);
    }

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        var target = context.DnsEndPoint;
        if (target.Port != 443)
            throw new HttpRequestException("Outbound destination is not allowed.");
        var addresses = await Dns.GetHostAddressesAsync(target.Host, token);
        if (!ArePublicAddresses(addresses))
            throw new HttpRequestException("Outbound destination is not allowed.");

        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, target.Port), token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException)
            {
                socket.Dispose();
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        throw new HttpRequestException("Outbound connection unavailable.");
    }
}
