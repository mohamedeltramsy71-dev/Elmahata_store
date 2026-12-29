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

    [Fact]
    public async Task Invalid_correction_rolls_back_and_a_valid_correction_revises_two_days()
    {
        using var firstClient = await OwnerClientAsync();
        var machine = await RegisterAsync(firstClient);
        var firstDate = machine.StartDate;
        var first = await CloseAsync(firstClient, machine.Id, firstDate, machine.RowVersion, 75m);
        Factory.Clock.Advance(TimeSpan.FromDays(1));
        using var owner = ClientOf(await ReadyOwnerAsync());
        var secondDate = firstDate.AddDays(1);
        var second = await CloseAsync(owner, machine.Id, secondDate, first.MachineVersion, 50m);
        var path = DayPath(machine.Id, firstDate) + "/corrections";

        using var invalid = await SendAsync(owner, path, new
        {
            rowVersion = second.MachineVersion, operationId = Guid.NewGuid(),
            closingBalance = 40m, newTopUpAmount = 5m, reason = "Invalid next day",
        });
        (await CodeAsync(invalid)).ShouldBe("service_correction_invalid_balance");
        var intact = await PreviewAsync(owner, machine.Id, firstDate);
        intact.Revision.ShouldBe(1);
        intact.NetTopUps.ShouldBe(0m);
        intact.MachineVersion.SequenceEqual(second.MachineVersion).ShouldBeTrue();
        (await PreviewAsync(owner, machine.Id, secondDate)).Revision.ShouldBe(1);
        (await RecordsAsync(ActivityActions.ServiceDayCorrected)).ShouldBeEmpty();

        using var valid = await SendAsync(owner, path, new
        {
            rowVersion = second.MachineVersion, operationId = Guid.NewGuid(),
            closingBalance = 80m, newTopUpAmount = 10m, reason = "Found missing movement",
        });
        valid.StatusCode.ShouldBe(HttpStatusCode.OK);
        var correction = (await valid.Content.ReadFromJsonAsync<ServiceCorrectionResult>(Json, Token)).ShouldNotBeNull();
        correction.TopUps.ShouldHaveSingleItem().SignedAmount.ShouldBe(10m);
        correction.Closures.Count.ShouldBe(2);
        correction.Closures.ShouldAllBe(row => row.Revision == 2 && row.SupersedesId != null);
        correction.Closures[0].ConsumedAmount.ShouldBe(30m);
        correction.Closures[1].OpeningBalance.ShouldBe(80m);
        correction.Closures[1].ClosingBalance.ShouldBe(50m);
        correction.Closures[1].ConsumedAmount.ShouldBe(30m);

        Factory.Clock.Advance(TimeSpan.FromDays(1));
        using var followingClient = ClientOf(await ReadyOwnerAsync());
        (await PreviewAsync(followingClient, machine.Id, secondDate.AddDays(1))).OpeningBalance.ShouldBe(50m);
        (await RecordsAsync(ActivityActions.ServiceDayCorrected)).ShouldHaveSingleItem().Reason.ShouldBe("Found missing movement");
    }

    [Fact]
    public async Task Replacing_a_closed_day_top_up_keeps_the_original_and_appends_the_difference()
    {
        using var owner = await OwnerClientAsync();
        var machine = await RegisterAsync(owner);
        var path = $"/api/v1/service-machines/{machine.Id}/top-ups";
        using var posted = await SendAsync(owner, path, new { machine.RowVersion, operationId = Guid.NewGuid(), amount = 25m });
        posted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var topUp = (await posted.Content.ReadFromJsonAsync<ServiceTopUpResult>(Json, Token)).ShouldNotBeNull();
        var closed = await CloseAsync(owner, machine.Id, machine.StartDate, topUp.RowVersion, 100m);

        using var replaced = await SendAsync(owner, DayPath(machine.Id, machine.StartDate) + "/corrections", new
        {
            rowVersion = closed.MachineVersion, operationId = Guid.NewGuid(),
            originalTopUpId = topUp.Entry.Id, newTopUpAmount = 15m, reason = "Corrected amount",
        });
        replaced.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = (await replaced.Content.ReadFromJsonAsync<ServiceCorrectionResult>(Json, Token)).ShouldNotBeNull();
        result.TopUps.Select(row => row.SignedAmount).ShouldBe(new[] { -25m, 15m });
        result.TopUps[0].ReversalOfId.ShouldBe(topUp.Entry.Id);
        result.Closures.ShouldHaveSingleItem().ConsumedAmount.ShouldBe(15m);
        var history = (await owner.GetFromJsonAsync<ServiceTopUpHistory>(path, Json, Token)).ShouldNotBeNull();
        history.Entries.TotalCount.ShouldBe(3);
        history.NetTopUps.ShouldBe(15m);
    }

    [Fact]
    public async Task Reports_use_latest_closure_keep_period_totals_on_filtered_pages_and_export_the_same_rows()
    {
        using var owner = await OwnerClientAsync();
        var machine = await RegisterAsync(owner);
        using var missingResponse = await owner.PostAsJsonAsync($"/api/v1/service-providers/{machine.ProviderId}/machines",
            new { code = "M-02", displayName = "Pending terminal", initialBalance = 0m }, Token);
        missingResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var pending = (await missingResponse.Content.ReadFromJsonAsync<ServiceMachineDetails>(Token)).ShouldNotBeNull();
        using var pendingTopUp = await SendAsync(owner, $"/api/v1/service-machines/{pending.Id}/top-ups",
            new { pending.RowVersion, operationId = Guid.NewGuid(), amount = 12m });
        pendingTopUp.StatusCode.ShouldBe(HttpStatusCode.OK);

        var closed = await CloseAsync(owner, machine.Id, machine.StartDate, machine.RowVersion, 75m);
        using var correction = await SendAsync(owner, DayPath(machine.Id, machine.StartDate) + "/corrections",
            new { rowVersion = closed.MachineVersion, operationId = Guid.NewGuid(), newTopUpAmount = 5m, closingBalance = 70m, reason = "Report correction" });
        correction.StatusCode.ShouldBe(HttpStatusCode.OK);

        const string url = "/api/v1/reports/service-providers";
        var date = machine.StartDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var filters = $"?from={date}&to={date}&providerId={machine.ProviderId}&status=Closed&pageSize=1";
        var report = (await owner.GetFromJsonAsync<ServiceProviderReport>(url + filters, Json, Token)).ShouldNotBeNull();
        report.Totals.ExpectedMachineDays.ShouldBe(2);
        report.Totals.ClosedMachineDays.ShouldBe(1);
        report.Totals.ConfirmedConsumption.ShouldBe(35m);
        report.Totals.TotalConsumption.ShouldBeNull();
        report.Totals.OpeningBalance.ShouldBe(100m);
        report.Totals.ClosingBalance.ShouldBeNull();
        report.Days.Items.ShouldHaveSingleItem().Revision.ShouldBe(2);
        report.Days.TotalCount.ShouldBe(1);
        report.History.TotalCount.ShouldBe(3);
        report.History.Items.ShouldHaveSingleItem().Kind.ShouldBe(ServiceOperationKind.CloseDay);
        report.Providers.ShouldHaveSingleItem().Totals.ShouldBe(report.Totals);
        report.Branches.ShouldHaveSingleItem().BranchId.ShouldBe(machine.BranchId);

        var secondHistory = (await owner.GetFromJsonAsync<ServiceProviderReport>(
            url + filters + "&page=2&historyPage=2", Json, Token)).ShouldNotBeNull();
        secondHistory.Days.Items.ShouldBeEmpty();
        secondHistory.History.TotalCount.ShouldBe(3);
        secondHistory.History.Items.ShouldHaveSingleItem().Revision.ShouldBe(2);
        secondHistory.Totals.ShouldBe(report.Totals);
        var thirdHistory = (await owner.GetFromJsonAsync<ServiceProviderReport>(
            url + filters + "&historyPage=3", Json, Token)).ShouldNotBeNull();
        thirdHistory.Days.Items.ShouldHaveSingleItem().Revision.ShouldBe(2);
        thirdHistory.History.Items.ShouldHaveSingleItem().SignedAmount.ShouldBe(5m);
        var afterLast = (await owner.GetFromJsonAsync<ServiceProviderReport>(
            url + filters + "&historyPage=4", Json, Token)).ShouldNotBeNull();
        afterLast.History.Items.ShouldBeEmpty();
        afterLast.History.TotalCount.ShouldBe(3);

        var open = (await owner.GetFromJsonAsync<ServiceProviderReport>(
            url + filters.Replace("status=Closed", "status=Open", StringComparison.Ordinal), Json, Token)).ShouldNotBeNull();
        open.Days.Items.ShouldHaveSingleItem().MachineId.ShouldBe(pending.Id);
        open.History.TotalCount.ShouldBe(1);
        open.History.Items.ShouldHaveSingleItem().SignedAmount.ShouldBe(12m);
        open.Totals.ShouldBe(report.Totals);

        var unfiltered = (await owner.GetFromJsonAsync<ServiceProviderReport>(
            url + $"?from={date}&to={date}&providerId={machine.ProviderId}&pageSize=10", Json, Token)).ShouldNotBeNull();
        unfiltered.History.Items.Select(row => row.MachineId).ShouldBe(new[] { machine.Id, machine.Id, machine.Id, pending.Id });
        unfiltered.Totals.ShouldBe(report.Totals);

        using var workbookResponse = await owner.GetAsync(url + "/export/xlsx" + filters + "&page=2&historyPage=4", Token);
        workbookResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var book = new ClosedXML.Excel.XLWorkbook(await workbookResponse.Content.ReadAsStreamAsync(Token));
        var dayRows = book.Worksheet("الأيام");
        dayRows.LastRowUsed()!.RowNumber().ShouldBe(2);
        dayRows.Cell(2, 11).GetValue<decimal>().ShouldBe(35m);
        book.Worksheet("إصدارات الإقفال").LastRowUsed()!.RowNumber().ShouldBe(3);

        using var print = await owner.GetAsync(url + "/print" + filters, Token);
        print.StatusCode.ShouldBe(HttpStatusCode.OK);
        print.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        print.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("inline");
    }

    [Fact]
    public async Task Concurrent_top_ups_with_different_keys_and_the_same_operation_id_post_once()
    {
        using var owner = await OwnerClientAsync();
        var machine = await RegisterAsync(owner);
        var path = $"/api/v1/service-machines/{machine.Id}/top-ups";
        var operation = new { machine.RowVersion, operationId = Guid.NewGuid(), amount = 25m };
        var first = SendAsync(owner, path, operation);
        var second = SendAsync(owner, path, operation);
        await Task.WhenAll(first, second);
        using var a = await first;
        using var b = await second;
        new[] { a.StatusCode, b.StatusCode }.ShouldBe(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, ignoreOrder: true);
        (await CodeAsync(a.StatusCode == HttpStatusCode.Conflict ? a : b)).ShouldBe("service_operation_id_used");

        var history = (await owner.GetFromJsonAsync<ServiceTopUpHistory>(path, Json, Token)).ShouldNotBeNull();
        history.Entries.TotalCount.ShouldBe(1);
        history.Entries.Items.ShouldHaveSingleItem().OperationId.ShouldBe(operation.operationId);
        history.NetTopUps.ShouldBe(25m);
        (await RecordsAsync(ActivityActions.ServiceTopUpRecorded)).ShouldHaveSingleItem();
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
