using System.Net;
using Elmahata.API.Security;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class GoogleMetadataBoundaryTests
{
    [Fact]
    public async Task Only_fixed_google_documents_are_requested()
    {
        using var handler = new FixtureHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        using var client = new HttpClient(handler);
        var retriever = new GoogleMetadataRetriever(client);
        foreach (var address in new[] { "http://accounts.google.com/.well-known/openid-configuration",
            "https://accounts.google.com/other", "https://www.googleapis.com.evil.test/oauth2/v3/certs",
            "https://127.0.0.1/", GoogleMetadataRetriever.KeysAddress + "?extra=1" })
            await Should.ThrowAsync<IOException>(() => retriever.GetDocumentAsync(address, CancellationToken.None));
        handler.Calls.ShouldBe(0);
        (await retriever.GetDocumentAsync(GoogleMetadataRetriever.MetadataAddress, CancellationToken.None)).ShouldBe("{}");
        (await retriever.GetDocumentAsync(GoogleMetadataRetriever.KeysAddress, CancellationToken.None)).ShouldBe("{}");
        handler.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Non_successful_google_response_is_not_accepted()
    {
        using var handler = new FixtureHandler(_ => new HttpResponseMessage(HttpStatusCode.Redirect));
        using var client = new HttpClient(handler);
        var retriever = new GoogleMetadataRetriever(client);
        await Should.ThrowAsync<HttpRequestException>(() => retriever.GetDocumentAsync(GoogleMetadataRetriever.MetadataAddress, CancellationToken.None));
        handler.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Oversized_google_document_is_rejected_by_buffer_limit()
    {
        using var handler = new FixtureHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent(new byte[GoogleMetadataRetriever.MaxDocumentBytes + 1]) });
        using var client = new HttpClient(handler) { MaxResponseContentBufferSize = GoogleMetadataRetriever.MaxDocumentBytes };
        var retriever = new GoogleMetadataRetriever(client);
        await Should.ThrowAsync<HttpRequestException>(() => retriever.GetDocumentAsync(GoogleMetadataRetriever.KeysAddress, CancellationToken.None));
    }

    private sealed class FixtureHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }
}
