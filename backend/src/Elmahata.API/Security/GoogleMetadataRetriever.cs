using Microsoft.IdentityModel.Protocols;

namespace Elmahata.API.Security;

internal sealed class GoogleMetadataRetriever(HttpClient client) : IDocumentRetriever
{
    internal const string MetadataAddress = "https://accounts.google.com/.well-known/openid-configuration";
    internal const string KeysAddress = "https://www.googleapis.com/oauth2/v3/certs";
    internal const int MaxDocumentBytes = 1024 * 1024;

    public async Task<string> GetDocumentAsync(string address, CancellationToken cancel)
    {
        if (address != MetadataAddress && address != KeysAddress)
            throw new IOException("Google identity document destination is not allowed.");

        using var response = await client.GetAsync(address, HttpCompletionOption.ResponseContentRead, cancel);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancel);
    }
}
