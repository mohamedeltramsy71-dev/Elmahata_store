using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.API.Dates;
using Elmahata.Application.Common;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

// None of these requests reaches the database.
[Collection(DatabaseTestGroup.Name)]
public class DateHandlingTests
{
    private const string Before = "2026-01-05T21:59:59Z";
    private const string Midnight = "2026-01-05T22:00:00Z";
    private const string After = "2026-01-05T22:00:01Z";

    private readonly ApiFactory _factory;

    public DateHandlingTests(ApiFactory factory)
    {
        _factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // "%2B" is how a query writes "+".
    [Theory]
    [InlineData("from=2026-01-05T22:00:00Z", Midnight + "," + After)]
    [InlineData("from=2026-01-06T00:00:00%2B02:00", Midnight + "," + After)]
    [InlineData("from=2026-01-05T17:00:00-05:00", Midnight + "," + After)]
    [InlineData("to=2026-01-05T22:00:00Z", Before)]
    [InlineData("to=2026-01-06T00:00:00%2B02:00", Before)]
    [InlineData("from=2026-01-05T22:00Z&to=2026-01-05T22:00:00.5Z", Midnight)]
    [InlineData("from=&to=", Before + "," + Midnight + "," + After)]
    public async Task Filter_is_correct_around_its_boundaries(string query, string expected)
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, $"/test/dates/filter?{query}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var moments = await response.Content.ReadFromJsonAsync<string[]>(Token);
        string.Join(',', moments.ShouldNotBeNull()).ShouldBe(expected);
    }

    [Theory]
    [InlineData("2026-01-05T22:00:00")]
    [InlineData("2026-01-05")]
    [InlineData("01/05/2026 22:00:00Z")]
    [InlineData("yesterday")]
    public async Task Query_time_without_a_zone_is_refused(string text)
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, $"/test/dates/filter?from={Uri.EscapeDataString(text)}");

        await ShouldRefuseAsync(response, "from");
    }

    [Fact]
    public async Task Query_time_arrives_in_utc()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, "/test/dates/query?at=2026-01-06T00:00:00%2B02:00");

        await ShouldAnswerAsync(response, Midnight, "Utc");
    }

    [Theory]
    [InlineData("2026-01-05T22:00:00Z")]
    [InlineData("2026-01-06T00:00:00+02:00")]
    public async Task Body_time_arrives_in_utc(string text)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, new { at = text });

        await ShouldAnswerAsync(response, Midnight, "Utc");
    }

    [Theory]
    [InlineData("2026-01-05T22:00:00")]
    [InlineData("2026-01-05")]
    [InlineData("")]
    public async Task Body_time_without_a_zone_is_refused(string text)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, new { at = text });

        await ShouldRefuseAsync(response, "at");
    }

    [Fact]
    public async Task Stored_time_is_written_as_utc()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, "/test/dates/stored");

        await ShouldAnswerAsync(response, "2026-01-05T10:30:00Z", "Unspecified");
    }

    [Fact]
    public void Local_time_is_converted_before_it_is_written()
    {
        var utc = new DateTime(2026, 1, 5, 22, 0, 0, DateTimeKind.Utc);
        var options = new JsonSerializerOptions { Converters = { new UtcDateTimeJsonConverter() } };

        var json = JsonSerializer.Serialize<DateTime?>(utc.ToLocalTime(), options);

        json.ShouldBe($"\"{Midnight}\"");
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string path) =>
        client.GetAsync(new Uri(path, UriKind.Relative), Token);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object body) =>
        client.PostAsJsonAsync(new Uri("/test/dates/body", UriKind.Relative), body, Token);

    private static async Task ShouldAnswerAsync(HttpResponseMessage response, string at, string kind)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("at").GetString().ShouldBe(at);
        body.GetProperty("kind").GetString().ShouldBe(kind);
    }

    private static async Task ShouldRefuseAsync(HttpResponseMessage response, string field)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("code").GetString().ShouldBe(ErrorCodes.ValidationFailed);
        body.GetProperty("errors").GetProperty(field)[0].GetString()
            .ShouldBe(ValidationMessages.DateTimeWithZone);
    }
}
