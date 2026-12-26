using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.WebStore;
using Microsoft.Extensions.Configuration;

namespace Elmahata.Infrastructure.Security;

public sealed class CustomerProofDelivery(HttpClient client, IConfiguration configuration) : ICustomerProofDelivery
{
    public Task SendEmailAsync(string email, string purpose, string token, CancellationToken cancellationToken) =>
        SendAsync("Email", email, purpose, token, cancellationToken);

    public Task SendPhoneAsync(string phone, string token, CancellationToken cancellationToken) =>
        SendAsync("Phone", phone, "signup", token, cancellationToken);

    public Task SendOrderCodeAsync(string phone, string token, CancellationToken cancellationToken) =>
        SendAsync("Phone", phone, "web-order", token, cancellationToken);

    private async Task SendAsync(string channel, string recipient, string purpose, string token, CancellationToken cancellationToken)
    {
        var settings = configuration.GetSection($"WebCustomerProof:{channel}");
        if (!Uri.TryCreate(settings["Endpoint"], UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new CustomerProofUnavailableException();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new { recipient, purpose, token }),
        };
        if (settings["BearerToken"] is { Length: > 0 } credential)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        }

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new CustomerProofUnavailableException();
            }
        }
        catch (HttpRequestException)
        {
            throw new CustomerProofUnavailableException();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CustomerProofUnavailableException();
        }
    }
}
