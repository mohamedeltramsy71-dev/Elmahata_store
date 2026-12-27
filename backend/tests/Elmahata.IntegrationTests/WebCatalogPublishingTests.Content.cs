using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.WebStore;
using Elmahata.Domain.WebStore;
using Microsoft.Extensions.DependencyInjection;
using Elmahata.Infrastructure.Persistence;
using System.Text.Json;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    // Deliberately inert test text. It must survive JSON decoding exactly, not
    // become executable markup, nor be stored with HTML entities substituted.
    private const string PlainTextFixture = "<img src=x onerror='test'> & \"quote\" &lt;literal&gt;";

    private static async Task<string> AssertPlainJsonAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.GetValues("X-Content-Type-Options").ShouldHaveSingleItem().ShouldBe("nosniff");
        var raw = await response.Content.ReadAsStringAsync(Token);
        raw.ShouldNotContain("<");
        raw.ShouldNotContain(">");
        raw.ShouldNotContain("&");
        return raw;
    }

    [Fact]
    public async Task Page_text_is_preserved_as_json_on_write_replay_and_read()
    {
        await SeedAsync();
        var staff = await ReadyOwnerAsync();
        await ArrangeCartListingAsync();
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, staff);
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "plain-page-fixture");
        using var publicClient = Factory.CreateClient();
        // Even an HTML-preferring client must receive JSON from this endpoint.
        publicClient.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        const string route = "/api/v1/web-admin/pages";
        var body = new WebPageRequest("text-fixture", PlainTextFixture, WebPageRule.Featured,
            null, null, null, 8, 0, true);
        using var created = await admin.PostAsJsonAsync(route, body, OrderJson, Token);
        using var replayed = await admin.PostAsJsonAsync(route, body, OrderJson, Token);
        using var originalJson = JsonDocument.Parse(await AssertPlainJsonAsync(created));
        using var replayJson = JsonDocument.Parse(await AssertPlainJsonAsync(replayed));
        originalJson.RootElement.GetProperty("title").GetString().ShouldBe(PlainTextFixture);
        replayJson.RootElement.GetProperty("title").GetString().ShouldBe(PlainTextFixture);
        replayJson.RootElement.GetProperty("id").GetInt64().ShouldBe(originalJson.RootElement.GetProperty("id").GetInt64());

        using var cards = await publicClient.GetAsync("/api/v1/store/pages", Token);
        using var cardsJson = JsonDocument.Parse(await AssertPlainJsonAsync(cards));
        cardsJson.RootElement.EnumerateArray().Single().GetProperty("title").GetString().ShouldBe(PlainTextFixture);
        using var adminCards = await admin.GetAsync(route, Token);
        using var adminJson = JsonDocument.Parse(await AssertPlainJsonAsync(adminCards));
        adminJson.RootElement.EnumerateArray().Single().GetProperty("title").GetString().ShouldBe(PlainTextFixture);
    }

    [Fact]
    public async Task Only_valid_persisted_video_identifiers_can_become_links()
    {
        await SeedAsync();
        var staff = await ReadyOwnerAsync();
        await ArrangeCartListingAsync();
        await using var scope = CreateScope();
        var branch = (await scope.ServiceProvider.GetRequiredService<WebCatalogScope>().PublicAsync(Token)).Value;
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WebVideos.AddRange(
            new WebVideo { BranchId = branch, YouTubeId = "../watch?v=", Position = WebVideoPosition.HomeTop,
                DurationSeconds = 20, IsActive = true },
            new WebVideo { BranchId = branch, YouTubeId = "M7lc1UVf-VE", Position = WebVideoPosition.HomeTop,
                DurationSeconds = 20, IsActive = true });
        await db.SaveChangesAsync(Token);
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, staff);
        using var visitor = Factory.CreateClient();
        var publicVideo = (await visitor.GetFromJsonAsync<WebVideoDetails[]>("/api/v1/store/videos", OrderJson, Token))!.ShouldHaveSingleItem();
        var adminVideo = (await admin.GetFromJsonAsync<WebVideoDetails[]>("/api/v1/web-admin/videos", OrderJson, Token))!.ShouldHaveSingleItem();
        foreach (var video in new[] { publicVideo, adminVideo })
        {
            video.Url.ShouldBe("https://www.youtube.com/watch?v=M7lc1UVf-VE");
            video.EmbedUrl.ShouldBe("https://www.youtube-nocookie.com/embed/M7lc1UVf-VE");
        }
    }

    [Fact]
    public async Task Content_is_branch_scoped_and_contact_retries_keep_the_same_delivery_key()
    {
        await SeedAsync();
        var staff = await ReadyOwnerAsync();
        await ArrangeCartListingAsync();
        await using var scope = CreateScope();
        var binding = scope.ServiceProvider.GetRequiredService<WebCatalogScope>();
        var branch = (await binding.PublicAsync(Token)).Value;
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, staff);
        using var publicClient = Factory.CreateClient();
        void Key(string key)
        {
            admin.DefaultRequestHeaders.Remove("Idempotency-Key");
            admin.DefaultRequestHeaders.Add("Idempotency-Key", key);
        }

        Key("publish-content-page");
        const string pageRoute = "/api/v1/web-admin/pages";
        using var published = await admin.PostAsJsonAsync(pageRoute,
            new WebPageRequest("cheap-picks", "Affordable phones", WebPageRule.Cheapest, null, null, null, 8, 0, true),
            OrderJson, Token);
        published.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = (await published.Content.ReadFromJsonAsync<WebPageCard>(OrderJson, Token))!;
        var detail = (await publicClient.GetFromJsonAsync<WebPageDetail>("/api/v1/store/pages/cheap-picks", OrderJson, Token))!;
        detail.Products.Single().Slug.ShouldBe("cart-phone");

        using var ranked = await admin.PutAsJsonAsync(pageRoute + $"/{page.Id}",
            new WebPageRequest("cheap-picks", "Popular phones", WebPageRule.BestSelling, null, null, null, 10, 0, true),
            OrderJson, Token);
        ranked.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await publicClient.GetFromJsonAsync<WebPageDetail>("/api/v1/store/pages/cheap-picks", OrderJson, Token))!
            .Products.Single().Slug.ShouldBe("cart-phone");

        const string videoRoute = "/api/v1/web-admin/videos";
        Key("bad-video-link");
        using var bad = await admin.PostAsJsonAsync(videoRoute,
            new WebVideoRequest("https://youtube.com.evil.test/watch?v=M7lc1UVf-VE", WebVideoPosition.HomeTop, 0, 20, true), OrderJson, Token);
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        Key("good-video-link");
        using var good = await admin.PostAsJsonAsync(videoRoute,
            new WebVideoRequest("https://youtu.be/M7lc1UVf-VE", WebVideoPosition.HomeTop, 0, 20, true), OrderJson, Token);
        good.StatusCode.ShouldBe(HttpStatusCode.OK);
        var video = (await publicClient.GetFromJsonAsync<WebVideoDetails[]>("/api/v1/store/videos", OrderJson, Token))!.Single();
        video.EmbedUrl.ShouldBe("https://www.youtube-nocookie.com/embed/M7lc1UVf-VE");
        video.DurationSeconds.ShouldBe(20);

        using var settings = await admin.PutAsJsonAsync($"/api/v1/web-admin/settings/branches/{branch}/contact",
            new WebContactSettingsRequest("01012345678", "store-contact@example.com"), Token);
        settings.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var configured = await admin.PutAsJsonAsync($"/api/v1/web-admin/settings/branches/{branch}/contact",
            new WebContactSettingsRequest("01012345678", "store-contact@gmail.com"), Token);
        configured.StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = (await publicClient.GetFromJsonAsync<PublicWebContact>("/api/v1/store/contact", Token))!;
        options.WhatsAppUrl.ShouldBe("https://wa.me/201012345678");
        options.CanSend.ShouldBeTrue();

        var gateway = new RetryContactGateway();
        var contact = ActivatorUtilities.CreateInstance<WebContact>(scope.ServiceProvider, gateway);
        var submission = new PostWebContactRequest(Guid.NewGuid(), "Customer", "reply@example.test", PlainTextFixture);
        var first = await contact.SubmitAsync(branch, submission, Token);
        first.Value.Status.ShouldBe(WebContactStatus.Failed);
        var second = await contact.SubmitAsync(branch, submission, Token);
        second.Value.Status.ShouldBe(WebContactStatus.Failed);
        gateway.Keys.Count.ShouldBe(1);
        var message = (await contact.ListAsync(branch, null, Token)).Single();
        message.Body.ShouldBe(PlainTextFixture);
        using var contactList = await admin.GetAsync("/api/v1/web-admin/contact", Token);
        using var contactJson = JsonDocument.Parse(await AssertPlainJsonAsync(contactList));
        contactJson.RootElement.EnumerateArray().Single().GetProperty("body").GetString().ShouldBe(PlainTextFixture);
        (await contact.RetryAsync(branch, message.Id, Token)).Value.Status.ShouldBe(WebContactStatus.Sent);
        (await contact.RetryAsync(branch, message.Id, Token)).Value.Status.ShouldBe(WebContactStatus.Sent);
        gateway.Keys.ShouldBe(new[] { submission.SubmissionId, submission.SubmissionId });
        (await publicClient.GetFromJsonAsync<WebContactReceipt>($"/api/v1/store/contact/{submission.SubmissionId}", OrderJson, Token))!
            .Status.ShouldBe(WebContactStatus.Sent);
    }

    private sealed class RetryContactGateway : IWebContactDelivery
    {
        public List<Guid> Keys { get; } = [];

        public Task<bool> SendAsync(Guid messageId, string destination, string sender, string replyTo, string body, CancellationToken token)
        {
            destination.ShouldBe("store-contact@gmail.com");
            body.ShouldBe(PlainTextFixture);
            Keys.Add(messageId);
            return Task.FromResult(Keys.Count > 1);
        }
    }
}
