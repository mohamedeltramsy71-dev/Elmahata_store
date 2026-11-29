using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class LoggingTests : AccessTest
{
    private const string CorrelationHeader = "X-Correlation-Id";
    private const string AppInfo = "/api/v1/app/info";
    private const string Login = "/api/v1/auth/login";

    // Generated, so no password is stored in the repository.
    private readonly string _password = $"Aa1-{Guid.NewGuid():N}";
    private readonly string _newPassword = $"Bb2-{Guid.NewGuid():N}";
    private readonly string _wrongPassword = $"Cc3-{Guid.NewGuid():N}";

    public LoggingTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Request_is_written_as_one_json_entry()
    {
        using var client = Factory.CreateClient();
        var id = NewId();

        using var response = await SendAsync(client, HttpMethod.Get, AppInfo, id);

        var entry = await RequestEntryAsync(id);
        entry.GetProperty("Method").GetString().ShouldBe("GET");
        entry.GetProperty("Path").GetString().ShouldBe(AppInfo);
        entry.GetProperty("StatusCode").GetInt32().ShouldBe(200);
        entry.GetProperty("ElapsedMs").GetInt64().ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task Entry_names_the_signed_in_user()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        using var login = await SendAsync(client, HttpMethod.Post, Login, NewId(), Credentials(user, _password));
        var accessToken = Text(await BodyAsync(login), "accessToken");
        var id = NewId();

        using var response = await SendAsync(client, HttpMethod.Get, "/api/v1/auth/me", id, accessToken: accessToken);

        var entry = await RequestEntryAsync(id);
        entry.GetProperty("UserId").GetInt32().ShouldBe(user.Id);
    }

    [Fact]
    public async Task Unexpected_failure_is_written_with_its_correlation_id()
    {
        using var client = Factory.CreateClient();
        var id = NewId();

        using var response = await SendAsync(client, HttpMethod.Get, "/test/errors/crash", id);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await RequestEntryAsync(id)).GetProperty("StatusCode").GetInt32().ShouldBe(500);
        ReadLines().ShouldContain(line =>
            line.Contains(id, StringComparison.Ordinal)
            && line.Contains(ErrorProbeController.InternalDetail, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Secrets_never_reach_the_log()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var querySecret = $"query-{Guid.NewGuid():N}";

        using var refused = await SendAsync(
            client, HttpMethod.Post, Login, NewId(), Credentials(user, _wrongPassword));
        using var login = await SendAsync(client, HttpMethod.Post, Login, NewId(), Credentials(user, _password));
        var session = await BodyAsync(login);
        var accessToken = Text(session, "accessToken");
        var refreshToken = Text(session, "refreshToken");

        using var refreshed = await SendAsync(
            client, HttpMethod.Post, "/api/v1/auth/refresh", NewId(), new { refreshToken });
        var renewed = await BodyAsync(refreshed);
        using var changed = await SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/auth/change-password",
            NewId(),
            new { currentPassword = _password, newPassword = _newPassword },
            Text(renewed, "accessToken"));
        using var crashed = await SendAsync(
            client, HttpMethod.Get, $"/test/errors/crash?password={querySecret}", NewId());
        var lastId = NewId();
        using var info = await SendAsync(client, HttpMethod.Get, $"{AppInfo}?token={querySecret}", lastId);

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await RequestEntryAsync(lastId);
        var log = string.Join('\n', ReadLines());
        string[] secrets =
        [
            _password,
            _newPassword,
            _wrongPassword,
            accessToken,
            refreshToken,
            Text(renewed, "accessToken"),
            Text(renewed, "refreshToken"),
            querySecret,
        ];

        foreach (var secret in secrets)
        {
            log.Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
        }
    }

    private static string NewId() => $"test-{Guid.NewGuid():N}";

    private static object Credentials(User user, string password) => new { userName = user.UserName, password };

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string correlationId,
        object? body = null,
        string? accessToken = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add(CorrelationHeader, correlationId);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await client.SendAsync(request, Token);
    }

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).GetString().ShouldNotBeNull();

    private static bool IsRequestEntry(JsonElement entry, string correlationId) =>
        entry.TryGetProperty("ElapsedMs", out _)
        && entry.TryGetProperty("CorrelationId", out var id)
        && id.GetString() == correlationId;

    // The entry is written after the response is sent, so it may take a moment.
    private async Task<JsonElement> RequestEntryAsync(string correlationId)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            foreach (var line in ReadLines().Where(line => line.Contains(correlationId, StringComparison.Ordinal)))
            {
                var entry = JsonSerializer.Deserialize<JsonElement>(line);

                if (IsRequestEntry(entry, correlationId))
                {
                    return entry;
                }
            }

            await Task.Delay(50, Token);
        }

        throw new InvalidOperationException($"The request '{correlationId}' was not logged.");
    }

    // The application still has the file open, so it is opened for shared reading.
    private List<string> ReadLines()
    {
        var lines = new List<string>();

        if (!Directory.Exists(Factory.LogFolder))
        {
            return lines;
        }

        foreach (var path in Directory.EnumerateFiles(Factory.LogFolder))
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);

            while (reader.ReadLine() is { } line)
            {
                // A line that is still being written does not end the object yet.
                if (line.EndsWith('}'))
                {
                    lines.Add(line);
                }
            }
        }

        return lines;
    }

    private HttpClient CreateClient() =>
        Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private async Task<User> AddCashierAsync()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var user = await context.Users.SingleAsync(item => item.Id == cashier.Id, Token);
        user.PasswordHash = hasher.Hash(_password);
        await context.SaveChangesAsync(Token);

        return user;
    }
}
