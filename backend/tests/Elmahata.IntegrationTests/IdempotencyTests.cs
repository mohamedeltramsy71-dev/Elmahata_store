using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Idempotency;
using Elmahata.Domain.Idempotency;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class IdempotencyTests : AccessTest
{
    private const string Roles = "/test/idempotency/roles";
    private const string Quiet = "/test/idempotency/roles/quiet";
    private const string Ten = "0123456789";

    private const string TooLongKey =
        Ten + Ten + Ten + Ten + Ten + Ten + Ten + Ten + Ten + Ten + "x";

    public IdempotencyTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Retry_returns_the_first_response_without_running_again()
    {
        using var client = await SignInAsync();
        var key = NewKey();
        var name = NewName();

        using var first = await PostAsync(client, Roles, key, name);
        using var retry = await PostAsync(client, Roles, key, name);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        retry.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await TextAsync(retry)).ShouldBe(await TextAsync(first));
        (await CountRolesAsync(name)).ShouldBe(1);
        var saved = (await FindKeyAsync(key)).ShouldNotBeNull();
        saved.StatusCode.ShouldBe(201);
        saved.Method.ShouldBe("POST");
        saved.Path.ShouldBe(Roles);
        (saved.ExpiresAtUtc - saved.CreatedAtUtc).ShouldBe(TimeSpan.FromDays(7));
    }

    [Fact]
    public async Task Requests_sent_together_run_once()
    {
        using var client = await SignInAsync();
        var key = NewKey();
        var name = NewName();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => PostAsync(client, Roles, key, name)));

        var bodies = new List<string>();

        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Created);
                bodies.Add(await TextAsync(response));
            }
        }

        bodies.Distinct().Count().ShouldBe(1);
        (await CountRolesAsync(name)).ShouldBe(1);
    }

    [Theory]
    [InlineData(Roles, "-other")]
    [InlineData(Roles + "?copy=2", "")]
    [InlineData(Quiet, "")]
    public async Task Key_of_another_request_is_refused(string path, string suffix)
    {
        using var client = await SignInAsync();
        var key = NewKey();
        var name = NewName();
        using var first = await PostAsync(client, Roles, key, name);

        using var second = await PostAsync(client, path, key, name + suffix);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        await ShouldFailAsync(second, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        (await CountRolesAsync(name + suffix)).ShouldBe(suffix.Length == 0 ? 1 : 0);
    }

    [Fact]
    public async Task Every_user_has_keys_of_their_own()
    {
        using var client = await SignInAsync();
        using var other = await SignInAsync();
        var key = NewKey();

        using var first = await PostAsync(client, Roles, key, NewName());
        using var second = await PostAsync(other, Roles, key, NewName());

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Request_without_a_key_is_refused()
    {
        using var client = await SignInAsync();
        var name = NewName();

        using var response = await PostAsync(client, Roles, key: null, name);

        await ShouldFailAsync(response, HttpStatusCode.BadRequest, ErrorCodes.IdempotencyKeyRequired);
        (await CountRolesAsync(name)).ShouldBe(0);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData(TooLongKey)]
    public async Task Unusable_key_is_refused(string key)
    {
        using var client = await SignInAsync();
        var name = NewName();

        using var response = await PostAsync(client, Roles, key, name);

        await ShouldFailAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidIdempotencyKey);
        (await CountRolesAsync(name)).ShouldBe(0);
    }

    [Theory]
    [InlineData(IdempotencyProbeController.RefuseHeader, HttpStatusCode.Conflict)]
    [InlineData(IdempotencyProbeController.CrashHeader, HttpStatusCode.InternalServerError)]
    public async Task Failed_request_is_undone_and_may_be_retried(string failure, HttpStatusCode status)
    {
        using var client = await SignInAsync();
        var key = NewKey();
        var name = NewName();

        using var failed = await PostAsync(client, Roles, key, name, failure);
        var rolesAfterFailure = await CountRolesAsync(name);
        var keyAfterFailure = await FindKeyAsync(key);
        using var retry = await PostAsync(client, Roles, key, name);

        failed.StatusCode.ShouldBe(status);
        rolesAfterFailure.ShouldBe(0);
        keyAfterFailure.ShouldBeNull();
        retry.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await CountRolesAsync(name)).ShouldBe(1);
    }

    [Fact]
    public async Task Invalid_body_leaves_the_key_free()
    {
        using var client = await SignInAsync();
        var key = NewKey();

        using var invalid = await PostAsync(client, Roles, key, name: string.Empty);
        using var corrected = await PostAsync(client, Roles, key, NewName());

        await ShouldFailAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        corrected.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Response_without_a_body_is_repeated()
    {
        using var client = await SignInAsync();
        var key = NewKey();
        var name = NewName();

        using var first = await PostAsync(client, Quiet, key, name);
        using var retry = await PostAsync(client, Quiet, key, name);

        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        retry.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CountRolesAsync(name)).ShouldBe(1);
    }

    [Fact]
    public async Task Expired_key_may_be_used_again()
    {
        using var client = await SignInAsync();
        var key = NewKey();
        using var first = await PostAsync(client, Roles, key, NewName());
        await ExpireAsync(key);
        var name = NewName();

        using var second = await PostAsync(client, Roles, key, name);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await CountRolesAsync(name)).ShouldBe(1);
    }

    [Fact]
    public async Task Cleanup_removes_only_expired_keys()
    {
        var user = await AddStaffAsync(UserType.DesktopStaff);
        var expired = await AddKeyAsync(user.Id, TimeSpan.FromMinutes(-1));
        var current = await AddKeyAsync(user.Id, TimeSpan.FromMinutes(1));

        await using var scope = CreateScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<IdempotencyService>()
            .DeleteExpiredAsync(Token);

        deleted.ShouldBe(1);
        (await FindKeyAsync(expired)).ShouldBeNull();
        (await FindKeyAsync(current)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Application_removes_expired_keys_by_itself()
    {
        var user = await AddStaffAsync(UserType.DesktopStaff);
        var expired = await AddKeyAsync(user.Id, TimeSpan.FromMinutes(-1));
        using var factory = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(
            configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Idempotency:CleanupEnabled"] = "true" })));

        using var client = factory.CreateClient();
        var remaining = await FindKeyAsync(expired);

        for (var attempt = 0; attempt < 100 && remaining is not null; attempt++)
        {
            await Task.Delay(50, Token);
            remaining = await FindKeyAsync(expired);
        }

        remaining.ShouldBeNull();
    }

    private static string NewKey() => Guid.NewGuid().ToString();

    private static string NewName() => $"r-{Guid.NewGuid():N}";

    private static Task<string> TextAsync(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync(Token);

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string path,
        string? key,
        string name,
        string? failure = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = JsonContent.Create(new { name }),
        };

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        if (failure is not null)
        {
            request.Headers.Add(failure, "1");
        }

        return await client.SendAsync(request, Token);
    }

    private static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("code").GetString().ShouldBe(code);
    }

    private async Task<HttpClient> SignInAsync()
    {
        var user = await AddStaffAsync(UserType.DesktopStaff);
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    private async Task<int> CountRolesAsync(string name)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Roles.CountAsync(role => role.Name == name, Token);
    }

    private async Task<IdempotencyKey?> FindKeyAsync(string key)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .IdempotencyKeys.AsNoTracking().SingleOrDefaultAsync(item => item.Key == key, Token);
    }

    private async Task<string> AddKeyAsync(int userId, TimeSpan lifeLeft)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = Factory.Clock.UtcNow;
        var item = new IdempotencyKey
        {
            UserId = userId,
            Key = NewKey(),
            Method = "POST",
            Path = Roles,
            RequestHash = new string('0', 64),
            StatusCode = 204,
            CreatedAtUtc = now.AddDays(-1),
            ExpiresAtUtc = now + lifeLeft,
        };
        context.IdempotencyKeys.Add(item);
        await context.SaveChangesAsync(Token);

        return item.Key;
    }

    private async Task ExpireAsync(string key)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var item = await context.IdempotencyKeys.SingleAsync(entry => entry.Key == key, Token);
        item.ExpiresAtUtc = Factory.Clock.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync(Token);
    }
}
