using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.WebStore;
using Microsoft.Extensions.Configuration;

namespace Elmahata.Infrastructure.Security;

public sealed class WebContactDelivery(HttpClient client, IConfiguration configuration) : IWebContactDelivery
{
    public async Task<bool> SendAsync(Guid messageId, string destination, string sender, string replyTo, string body, CancellationToken token)
    {
        var settings = configuration.GetSection("WebContactDelivery");
        if (!Uri.TryCreate(settings["Endpoint"], UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
            return false;

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new { messageId, recipient = destination, sender, replyTo, body }),
        };
        request.Headers.Add("Idempotency-Key", messageId.ToString("N"));
        if (settings["BearerToken"] is { Length: > 0 } credential)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
    }
}
