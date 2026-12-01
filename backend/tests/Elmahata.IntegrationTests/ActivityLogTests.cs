using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.API.Activity;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class ActivityLogTests : AccessTest
{
    private const string Logs = "/api/v1/activity-logs";

    private static readonly DateTime Noon = new(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);

    public ActivityLogTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Record_is_saved_only_by_the_save_of_its_operation()
    {
        await using var scope = CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<IActivityLogger>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        logger.Add(Entry());
        var beforeSave = await CountAsync();
        await context.SaveChangesAsync(Token);

        beforeSave.ShouldBe(0);
        (await CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Record_is_undone_together_with_its_operation()
    {
        await using var scope = CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<IActivityLogger>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await using (var transaction = await context.Database.BeginTransactionAsync(Token))
        {
            logger.Add(Entry());
            await context.SaveChangesAsync(Token);
            await transaction.RollbackAsync(Token);
        }

        (await CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Record_takes_the_current_user_and_address_unless_an_actor_is_stated()
    {
        var user = await AddStaffAsync(UserType.DesktopStaff);
        var other = await AddStaffAsync(UserType.DesktopStaff);
        var branchId = await AddBranchAsync();
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = new ActivityLogger(
            context,
            Factory.Clock,
            new SomeUser(user.Id, branchId),
            new SomeOrigin("203.0.113.9"));

        logger.Add(Entry());
        logger.Add(Entry() with { Actor = ActivityActor.Of(other) });
        await context.SaveChangesAsync(Token);

        // Found by their user, because one save does not promise the order of the new ids.
        var records = await ReadRecordsAsync();
        var current = records.Single(record => record.UserId == user.Id);
        current.BranchId.ShouldBe(branchId);
        current.IpAddress.ShouldBe("203.0.113.9");
        records.Single(record => record.UserId == other.Id).BranchId.ShouldBeNull();
    }

    [Theory]
    [InlineData("FK_ActivityLogs_Branches_BranchId", 999999, null)]
    [InlineData("FK_ActivityLogs_Terminals_TerminalId", null, 999999)]
    public async Task Record_cannot_name_a_branch_or_terminal_that_does_not_exist(
        string constraint,
        int? branchId,
        int? terminalId)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.ActivityLogs.Add(new ActivityLog
        {
            Action = "Test.Done",
            EntityType = "Item",
            CreatedAtUtc = Noon,
            BranchId = branchId,
            TerminalId = terminalId,
        });

        var failure = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Token));

        failure.InnerException.ShouldNotBeNull().Message.ShouldContain(constraint);
    }

    [Fact]
    public async Task Values_are_saved_as_readable_json()
    {
        await using var scope = CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<IActivityLogger>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        logger.Add(Entry() with
        {
            OldValues = new { UserType = UserType.DesktopStaff },
            NewValues = new { FullName = "محمد", MustChangePassword = true },
            Reason = "سبب",
        });
        await context.SaveChangesAsync(Token);

        var record = (await ReadRecordsAsync()).ShouldHaveSingleItem();
        record.OldValues.ShouldBe("""{"userType":"DesktopStaff"}""");
        record.NewValues.ShouldBe("""{"fullName":"محمد","mustChangePassword":true}""");
        record.Reason.ShouldBe("سبب");
    }

    [Theory]
    [InlineData("PasswordHash")]
    [InlineData("TemporaryPassword")]
    [InlineData("RefreshToken")]
    [InlineData("ClientSecret")]
    public async Task Secret_value_is_refused_at_any_depth(string name)
    {
        await using var scope = CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<IActivityLogger>();
        var values = new { Items = new[] { new Dictionary<string, string> { [name] = "x" } } };

        Should.Throw<InvalidOperationException>(() => logger.Add(Entry() with { NewValues = values }));
    }

    [Fact]
    public async Task Content_of_a_file_is_refused()
    {
        await using var scope = CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<IActivityLogger>();
        var values = new { Logo = new byte[] { 1, 2, 3 } };

        Should.Throw<InvalidOperationException>(() => logger.Add(Entry() with { OldValues = values }));
    }

    [Fact]
    public void Origin_is_the_address_of_the_client()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        var origin = new HttpRequestOrigin(new FixedContext(context));
        var outside = new HttpRequestOrigin(new FixedContext(context: null));

        origin.IpAddress.ShouldBe("203.0.113.9");
        outside.IpAddress.ShouldBeNull();
    }

    [Theory]
    [InlineData(Logs)]
    [InlineData(Logs + "/1")]
    public async Task Only_the_owner_reads_the_log(string path)
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var anonymous = Factory.CreateClient();
        using var staff = SignedInClient(cashier);

        using var unsigned = await anonymous.GetAsync(new Uri(path, UriKind.Relative), Token);
        using var refused = await staff.GetAsync(new Uri(path, UriKind.Relative), Token);

        unsigned.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_is_paged_with_the_newest_first()
    {
        using var client = await OwnerClientAsync();

        for (var minute = 0; minute < 5; minute++)
        {
            await AddRecordAsync($"Test.{minute}", Noon.AddMinutes(minute));
        }

        var body = await GetAsync(client, "?entityType=Item&page=2&pageSize=2");

        string.Join(',', Actions(body)).ShouldBe("Test.2,Test.1");
        body.GetProperty("page").GetInt32().ShouldBe(2);
        body.GetProperty("pageSize").GetInt32().ShouldBe(2);
        body.GetProperty("totalCount").GetInt32().ShouldBe(5);
        body.GetProperty("totalPages").GetInt32().ShouldBe(3);
    }

    [Theory]
    [InlineData("from=2026-03-10T12:00:00Z", "Test.Third,Test.Second")]
    [InlineData("to=2026-03-10T13:00:00Z", "Test.Second,Test.First")]
    [InlineData("from=2026-03-10T14:00:00%2B02:00&to=2026-03-10T13:00:00Z", "Test.Second")]
    [InlineData("action=Test.First", "Test.First")]
    [InlineData("entityId=2", "Test.Second")]
    [InlineData("branchId=902", "Test.Third")]
    [InlineData("branchId=901&entityId=2", "Test.Second")]
    public async Task Filters_narrow_the_list(string filter, string expected)
    {
        using var client = await OwnerClientAsync();
        var first = await AddBranchAsync();
        var second = await AddBranchAsync();
        await AddRecordAsync("Test.First", Noon.AddHours(-1), entityId: "1", branchId: first);
        await AddRecordAsync("Test.Second", Noon, entityId: "2", branchId: first);
        await AddRecordAsync("Test.Third", Noon.AddHours(1), entityId: "3", branchId: second);

        // The branches get their ids from the database, so the test names them by position.
        var query = filter
            .Replace("901", $"{first}", StringComparison.Ordinal)
            .Replace("902", $"{second}", StringComparison.Ordinal);
        var body = await GetAsync(client, $"?entityType=Item&{query}");

        string.Join(',', Actions(body)).ShouldBe(expected);
    }

    [Fact]
    public async Task User_filter_returns_the_records_of_one_user_with_their_name()
    {
        using var client = await OwnerClientAsync();
        var user = await AddStaffAsync(UserType.DesktopStaff);
        await AddRecordAsync("Test.Mine", Noon, userId: user.Id);
        await AddRecordAsync("Test.System", Noon);

        var body = await GetAsync(client, $"?userId={user.Id}");

        var item = body.GetProperty("items").EnumerateArray().ToList().ShouldHaveSingleItem();
        item.GetProperty("action").GetString().ShouldBe("Test.Mine");
        item.GetProperty("userFullName").GetString().ShouldBe(user.FullName);
        item.GetProperty("createdAtUtc").GetString().ShouldNotBeNull().ShouldEndWith("Z");
    }

    [Fact]
    public async Task Values_come_with_the_list_only_when_asked_for()
    {
        using var client = await OwnerClientAsync();
        await AddRecordAsync("Test.Change", Noon, newValues: """{"name":"x"}""");

        var summary = await GetAsync(client, "?action=Test.Change");
        var full = await GetAsync(client, "?action=Test.Change&includeValues=true");

        summary.GetProperty("items")[0].TryGetProperty("newValues", out _).ShouldBeFalse();
        full.GetProperty("items")[0].GetProperty("newValues").GetProperty("name").GetString().ShouldBe("x");
    }

    [Fact]
    public async Task Single_record_has_its_values()
    {
        using var client = await OwnerClientAsync();
        var id = await AddRecordAsync("Test.Change", Noon, newValues: """{"name":"x"}""");

        var body = await GetAsync(client, $"/{id}");

        body.GetProperty("id").GetInt64().ShouldBe(id);
        body.GetProperty("newValues").GetProperty("name").GetString().ShouldBe("x");
    }

    [Fact]
    public async Task Unknown_record_is_not_found()
    {
        using var client = await OwnerClientAsync();

        using var response = await client.GetAsync(new Uri($"{Logs}/999999", UriKind.Relative), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=0")]
    [InlineData("page=0")]
    [InlineData("from=2026-03-10T12:00:00")]
    [InlineData("userId=abc")]
    public async Task Unusable_filter_is_refused(string query)
    {
        using var client = await OwnerClientAsync();

        using var response = await client.GetAsync(new Uri($"{Logs}?{query}", UriKind.Relative), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("code").GetString().ShouldBe(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Largest_page_is_accepted()
    {
        using var client = await OwnerClientAsync();

        var body = await GetAsync(client, "?pageSize=100");

        body.GetProperty("pageSize").GetInt32().ShouldBe(100);
    }

    private static ActivityEntry Entry() => new("Test.Done", "Item", "1");

    private static List<string?> Actions(JsonElement body) => body.GetProperty("items")
        .EnumerateArray()
        .Select(item => item.GetProperty("action").GetString())
        .ToList();

    private static async Task<JsonElement> GetAsync(HttpClient client, string suffix)
    {
        using var response = await client.GetAsync(new Uri(Logs + suffix, UriKind.Relative), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private async Task<HttpClient> OwnerClientAsync()
    {
        await SeedAsync();

        return SignedInClient(await ReadyOwnerAsync());
    }

    private HttpClient SignedInClient(User user)
    {
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    private async Task<int> AddBranchAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = $"branch-{Guid.NewGuid():N}" };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);

        return branch.Id;
    }

    private async Task<long> AddRecordAsync(
        string action,
        DateTime createdAtUtc,
        string? entityId = null,
        int? userId = null,
        int? branchId = null,
        string? newValues = null)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var record = new ActivityLog
        {
            Action = action,
            EntityType = "Item",
            EntityId = entityId,
            CreatedAtUtc = createdAtUtc,
            UserId = userId,
            BranchId = branchId,
            NewValues = newValues,
        };
        context.ActivityLogs.Add(record);
        await context.SaveChangesAsync(Token);

        return record.Id;
    }

    private async Task<int> CountAsync() => (await ReadRecordsAsync()).Count;

    // The test has no branch of its own, so the branch filter is left out.
    private async Task<List<ActivityLog>> ReadRecordsAsync()
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters().OrderBy(record => record.Id).ToListAsync(Token);
    }

    private sealed class SomeUser(int userId, int branchId) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public int? UserId => userId;

        public int? BranchId => branchId;

        public bool HasAllBranchAccess => false;
    }

    // The real accessor shares its context with the whole flow of a test.
    private sealed class FixedContext(HttpContext? context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }

    private sealed class SomeOrigin(string address) : IRequestOrigin
    {
        public string? IpAddress => address;
    }
}
