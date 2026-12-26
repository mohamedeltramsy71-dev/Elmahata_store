using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.WebStore;
using Elmahata.Domain.WebStore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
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
        var submission = new PostWebContactRequest(Guid.NewGuid(), "Customer", "reply@example.test", "I have a question.");
        var first = await contact.SubmitAsync(branch, submission, Token);
        first.Value.Status.ShouldBe(WebContactStatus.Failed);
        var second = await contact.SubmitAsync(branch, submission, Token);
        second.Value.Status.ShouldBe(WebContactStatus.Failed);
        gateway.Keys.Count.ShouldBe(1);
        var message = (await contact.ListAsync(branch, null, Token)).Single();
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
            Keys.Add(messageId);
            return Task.FromResult(Keys.Count > 1);
        }
    }
}
