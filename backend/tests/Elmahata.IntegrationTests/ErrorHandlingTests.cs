using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

// None of these requests reaches the database.
[Collection(DatabaseTestGroup.Name)]
public class ErrorHandlingTests
{
    private const string CorrelationHeader = "X-Correlation-Id";
    private const string Login = "/api/v1/auth/login";

    private readonly ApiFactory _factory;

    public ErrorHandlingTests(ApiFactory factory)
    {
        _factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unexpected_failure_returns_a_clean_500()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, "/test/errors/crash");

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var text = await response.Content.ReadAsStringAsync(Token);
        text.ShouldNotContain(ErrorProbeController.InternalDetail);
        text.ShouldNotContain("Exception");
        text.ShouldNotContain("Elmahata");
        await ShouldBeProblemAsync(response, "internal_error");
    }

    [Theory]
    [InlineData("/test/errors/concurrency", HttpStatusCode.Conflict, "concurrency_conflict")]
    [InlineData("/test/errors/forbidden", HttpStatusCode.Forbidden, "forbidden")]
    [InlineData("/test/errors/missing", HttpStatusCode.NotFound, "not_found")]
    [InlineData("/api/v1/auth/me", HttpStatusCode.Unauthorized, "unauthorized")]
    public async Task Every_failure_has_the_same_shape(string path, HttpStatusCode status, string code)
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, path);

        response.StatusCode.ShouldBe(status);
        await ShouldBeProblemAsync(response, code);
    }

    [Fact]
    public async Task Expected_failure_carries_the_correlation_id()
    {
        using var client = _factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/auth/refresh", UriKind.Relative),
            new { },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldBeProblemAsync(response, "invalid_refresh_token");
    }

    [Fact]
    public async Task Rejected_client_version_carries_the_correlation_id()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Remove("X-Client-Version");

        using var response = await GetAsync(client, "/api/v1/auth/me");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldBeProblemAsync(response, "client_version_required");
    }

    [Fact]
    public async Task Unsupported_content_type_has_the_same_shape()
    {
        using var client = _factory.CreateClient();
        using var content = new StringContent("text", Encoding.UTF8, "text/plain");

        using var response = await client.PostAsync(new Uri(Login, UriKind.Relative), content, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        await ShouldBeProblemAsync(response, "unsupported_media_type");
    }

    [Fact]
    public async Task Missing_fields_are_named_in_arabic()
    {
        using var client = _factory.CreateClient();

        using var response = await PostJsonAsync(client, "{}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await ShouldBeProblemAsync(response, "validation_failed");
        FirstError(body, "userName").ShouldBe("هذا الحقل مطلوب.");
        FirstError(body, "password").ShouldBe("هذا الحقل مطلوب.");
    }

    [Fact]
    public async Task Too_long_value_states_the_limit()
    {
        using var client = _factory.CreateClient();
        var json = JsonSerializer.Serialize(new { userName = new string('a', 51), password = "x" });

        using var response = await PostJsonAsync(client, json);

        var body = await ShouldBeProblemAsync(response, "validation_failed");
        FirstError(body, "userName").ShouldBe("الحد الأقصى 50 حرفاً.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"userName": 5, "password": "x"}""")]
    public async Task Unreadable_body_reveals_nothing(string json)
    {
        using var client = _factory.CreateClient();

        using var response = await PostJsonAsync(client, json);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var text = await response.Content.ReadAsStringAsync(Token);
        text.ShouldNotContain("System.");
        text.ShouldNotContain("Elmahata");
        text.ShouldNotContain("LineNumber");
        await ShouldBeProblemAsync(response, "validation_failed");
    }

    [Fact]
    public async Task Successful_response_gets_a_new_correlation_id()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, "/api/v1/app/info");

        Guid.TryParseExact(CorrelationId(response), "N", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Correlation_id_of_the_client_is_kept()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(CorrelationHeader, "till-1-000042");

        using var response = await GetAsync(client, "/test/errors/crash");

        CorrelationId(response).ShouldBe("till-1-000042");
        await ShouldBeProblemAsync(response, "internal_error");
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("<script>")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Unacceptable_correlation_id_is_replaced(string received)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(CorrelationHeader, received);

        using var response = await GetAsync(client, "/api/v1/app/info");

        Guid.TryParseExact(CorrelationId(response), "N", out _).ShouldBeTrue();
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string path) =>
        client.GetAsync(new Uri(path, UriKind.Relative), Token);

    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        return await client.PostAsync(new Uri(Login, UriKind.Relative), content, Token);
    }

    private static string CorrelationId(HttpResponseMessage response) =>
        response.Headers.GetValues(CorrelationHeader).ShouldHaveSingleItem();

    private static async Task<JsonElement> ShouldBeProblemAsync(HttpResponseMessage response, string code)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("status").GetInt32().ShouldBe((int)response.StatusCode);
        body.GetProperty("code").GetString().ShouldBe(code);
        body.GetProperty("title").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("correlationId").GetString().ShouldBe(CorrelationId(response));

        return body;
    }

    private static string? FirstError(JsonElement body, string field) =>
        body.GetProperty("errors").GetProperty(field)[0].GetString();
}
