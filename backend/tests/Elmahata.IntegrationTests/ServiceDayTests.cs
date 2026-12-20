using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Elmahata.Application.Activity;
using Elmahata.Application.ServiceProviders;
using Elmahata.Domain.ServiceProviders;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ServiceDayTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public async Task Late_days_roll_forward_in_order_and_no_movement_is_explicit()
    {
        using var setup = await OwnerClientAsync();
        var machine = await RegisterAsync(setup);
        Factory.Clock.Advance(TimeSpan.FromDays(2));
        using var owner = ClientOf(await ReadyOwnerAsync());
        var firstDate = machine.StartDate;
        var currentDate = firstDate.AddDays(2);

        var waiting = await PreviewAsync(owner, machine.Id, currentDate);
        waiting.Status.ShouldBe(ServiceDayStatus.AwaitingPriorClose);
        waiting.OpeningBalance.ShouldBeNull();
        waiting.ConsumedAmount.ShouldBeNull();
        waiting.FirstMissingDate.ShouldBe(firstDate);

        using var early = await SendAsync(owner, ClosePath(machine.Id, currentDate),
            new { rowVersion = waiting.MachineVersion, operationId = Guid.NewGuid(), closingBalance = 50m });
        (await CodeAsync(early)).ShouldBe("service_missing_prior_close");

        using var invalid = await SendAsync(owner, ClosePath(machine.Id, firstDate),
            new { rowVersion = waiting.MachineVersion, operationId = Guid.NewGuid(), closingBalance = 100.01m });
        (await CodeAsync(invalid)).ShouldBe("service_reading_above_available");

        var first = await CloseAsync(owner, machine.Id, firstDate, waiting.MachineVersion, 75m);
        first.ConsumedAmount.ShouldBe(25m);
        first.FirstMissingDate.ShouldBe(firstDate.AddDays(1));

        var middlePreview = await PreviewAsync(owner, machine.Id, firstDate.AddDays(1));
        middlePreview.OpeningBalance.ShouldBe(75m);
        using var unchanged = await SendAsync(owner, ClosePath(machine.Id, firstDate.AddDays(1)),
            new { rowVersion = middlePreview.MachineVersion, operationId = Guid.NewGuid(), noMovement = true });
        unchanged.StatusCode.ShouldBe(HttpStatusCode.OK);
        var middle = (await unchanged.Content.ReadFromJsonAsync<ServiceDayDetails>(Json, Token)).ShouldNotBeNull();
        middle.ConsumedAmount.ShouldBe(0m);
        middle.ClosingBalance.ShouldBe(75m);

        var today = await PreviewAsync(owner, machine.Id, currentDate);
        today.OpeningBalance.ShouldBe(75m);
        today.Status.ShouldBe(ServiceDayStatus.Open);
        today.ConsumedAmount.ShouldBeNull();
        var logs = await RecordsAsync(ActivityActions.ServiceDayClosed);
        logs.Count.ShouldBe(2);
        logs.ShouldAllBe(log => log.BranchId == machine.BranchId);
    }

    [Fact]
    public async Task Concurrent_closes_write_one_revision()
    {
        using var owner = await OwnerClientAsync();
        var machine = await RegisterAsync(owner);
        var path = ClosePath(machine.Id, machine.StartDate);
        var a = SendAsync(owner, path, new { machine.RowVersion, operationId = Guid.NewGuid(), closingBalance = 60m });
        var b = SendAsync(owner, path, new { machine.RowVersion, operationId = Guid.NewGuid(), closingBalance = 70m });
        await Task.WhenAll(a, b);
        using var first = await a;
        using var second = await b;
        new[] { first.StatusCode, second.StatusCode }.ShouldBe(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, ignoreOrder: true);
        var day = await PreviewAsync(owner, machine.Id, machine.StartDate);
        day.Revision.ShouldBe(1);
        day.Status.ShouldBe(ServiceDayStatus.Closed);
        (await RecordsAsync(ActivityActions.ServiceDayClosed)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Top_up_and_close_compete_for_the_same_preview_version()
    {
        using var owner = await OwnerClientAsync();
        var machine = await RegisterAsync(owner);
        var prefix = $"/api/v1/service-machines/{machine.Id}";
        var topUp = SendAsync(owner, $"{prefix}/top-ups", new { machine.RowVersion, operationId = Guid.NewGuid(), amount = 25m });
        var close = SendAsync(owner, ClosePath(machine.Id, machine.StartDate),
            new { machine.RowVersion, operationId = Guid.NewGuid(), closingBalance = 90m });
        await Task.WhenAll(topUp, close);
        using var topping = await topUp;
        using var closing = await close;
        new[] { topping.StatusCode, closing.StatusCode }.ShouldBe(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, ignoreOrder: true);
        var day = await PreviewAsync(owner, machine.Id, machine.StartDate);
        if (topping.StatusCode == HttpStatusCode.OK)
        {
            day.NetTopUps.ShouldBe(25m);
            day.Status.ShouldBe(ServiceDayStatus.Open);
            using var unchanged = await SendAsync(owner, ClosePath(machine.Id, machine.StartDate),
                new { rowVersion = day.MachineVersion, operationId = Guid.NewGuid(), noMovement = true });
            (await CodeAsync(unchanged)).ShouldBe("service_day_has_movement");
            var closed = await CloseAsync(owner, machine.Id, machine.StartDate, day.MachineVersion, 90m);
            closed.ConsumedAmount.ShouldBe(35m);
        }
        else
        {
            day.NetTopUps.ShouldBe(0m);
            day.ConsumedAmount.ShouldBe(10m);
        }
    }

    private async Task<ServiceMachineDetails> RegisterAsync(HttpClient owner)
    {
        using var response = await owner.PostAsJsonAsync("/api/v1/service-providers", new { name = "Operator" }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var company = (await response.Content.ReadFromJsonAsync<ServiceCompanyDetails>(Token)).ShouldNotBeNull();
        using var registered = await owner.PostAsJsonAsync($"/api/v1/service-providers/{company.Id}/machines",
            new { code = "M-01", displayName = "Terminal", initialBalance = 100m }, Token);
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await registered.Content.ReadFromJsonAsync<ServiceMachineDetails>(Token)).ShouldNotBeNull();
    }

    private async Task<ServiceDayDetails> PreviewAsync(HttpClient owner, long id, DateOnly date) =>
        (await owner.GetFromJsonAsync<ServiceDayDetails>(DayPath(id, date), Json, Token)).ShouldNotBeNull();

    private async Task<ServiceDayDetails> CloseAsync(HttpClient owner, long id, DateOnly date, byte[] version, decimal reading)
    {
        using var response = await SendAsync(owner, ClosePath(id, date),
            new { rowVersion = version, operationId = Guid.NewGuid(), closingBalance = reading });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<ServiceDayDetails>(Json, Token)).ShouldNotBeNull();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient owner, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await owner.SendAsync(request, Token);
    }

    private static string DayPath(long id, DateOnly date) => $"/api/v1/service-machines/{id}/days/{date:yyyy-MM-dd}";
    private static string ClosePath(long id, DateOnly date) => DayPath(id, date) + "/close";
}
