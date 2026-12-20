using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.ServiceProviders;
using Elmahata.Domain.ServiceProviders;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ServiceTopUpTests(ApiFactory factory) : CatalogTestBase(factory)
{
    [Fact]
    public async Task Replay_has_one_effect_and_reversal_preserves_history_without_touching_finance()
    {
        using var owner = await OwnerClientAsync();
        var machine = await CreateMachineAsync(owner);
        var path = $"/api/v1/service-machines/{machine.Id}/top-ups";
        var payload = new { machine.RowVersion, operationId = Guid.NewGuid(), amount = 125.30m, reference = " counter " };
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var before = await FinanceCountsAsync(db);

        using var posted = await SendAsync(owner, path, payload, "top-up");
        posted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var first = (await posted.Content.ReadFromJsonAsync<ServiceTopUpResult>(Token)).ShouldNotBeNull();
        first.Entry.Reference.ShouldBe("counter");
        first.Entry.BusinessDate.ShouldBe(machine.StartDate);
        first.RowVersion.SequenceEqual(machine.RowVersion).ShouldBeFalse();

        using var replay = await SendAsync(owner, path, payload, "top-up");
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await replay.Content.ReadFromJsonAsync<ServiceTopUpResult>(Token)).ShouldNotBeNull().Entry.Id.ShouldBe(first.Entry.Id);
        using var reusedKey = await SendAsync(owner, path, new { machine.RowVersion, payload.operationId, amount = 10m }, "top-up");
        reusedKey.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var reusedOperation = await SendAsync(owner, path, payload, "another-key");
        (await CodeAsync(reusedOperation)).ShouldBe("service_operation_id_used");

        var reversePath = $"{path}/{first.Entry.Id}/reverse";
        using var reversed = await SendAsync(owner, reversePath,
            new { first.RowVersion, operationId = Guid.NewGuid(), reason = "Input error" }, "reverse");
        reversed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var reversal = (await reversed.Content.ReadFromJsonAsync<ServiceTopUpResult>(Token)).ShouldNotBeNull();
        reversal.Entry.SignedAmount.ShouldBe(-125.30m);
        reversal.Entry.ReversalOfId.ShouldBe(first.Entry.Id);
        reversal.NetTopUps.ShouldBe(0m);
        using var again = await SendAsync(owner, reversePath,
            new { reversal.RowVersion, operationId = Guid.NewGuid(), reason = "Duplicate" }, "reverse-again");
        (await CodeAsync(again)).ShouldBe("service_top_up_already_reversed");

        var history = (await owner.GetFromJsonAsync<ServiceTopUpHistory>($"{path}?pageSize=1", Token)).ShouldNotBeNull();
        history.NetTopUps.ShouldBe(0m);
        history.Entries.TotalCount.ShouldBe(2);
        history.Entries.Items.ShouldHaveSingleItem().Id.ShouldBe(first.Entry.Id);
        (await FinanceCountsAsync(db)).ShouldBe(before);
        (await RecordsAsync(ActivityActions.ServiceTopUpRecorded)).ShouldHaveSingleItem().BranchId.ShouldBe(machine.BranchId);
        (await RecordsAsync(ActivityActions.ServiceTopUpReversed)).ShouldHaveSingleItem().Reason.ShouldBe("Input error");
    }

    [Fact]
    public async Task A_closed_day_rejects_new_top_ups_and_reversals()
    {
        using var owner = await OwnerClientAsync();
        var machine = await CreateMachineAsync(owner);
        var path = $"/api/v1/service-machines/{machine.Id}/top-ups";
        using var posted = await SendAsync(owner, path,
            new { machine.RowVersion, operationId = Guid.NewGuid(), amount = 10m }, "top-up");
        posted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entry = (await posted.Content.ReadFromJsonAsync<ServiceTopUpResult>(Token)).ShouldNotBeNull();

        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var operation = new ServiceOperation
            {
                BranchId = machine.BranchId, MachineId = machine.Id, OperationId = Guid.NewGuid(),
                Kind = ServiceOperationKind.CloseDay, BusinessDate = entry.Entry.BusinessDate,
                ActorId = entry.Entry.ActorId, RecordedAtUtc = Factory.Clock.UtcNow,
                ProviderNameSnapshot = "Operator", MachineNameSnapshot = machine.DisplayName,
            };
            db.ServiceOperations.Add(operation);
            await db.SaveChangesAsync(Token);
            db.ServiceDayClosures.Add(new ServiceDayClosureRevision
            {
                BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = operation.Id,
                BusinessDate = operation.BusinessDate, Revision = 1, NetTopUps = 10m,
            });
            await db.SaveChangesAsync(Token);
        }

        using var add = await SendAsync(owner, path,
            new { entry.RowVersion, operationId = Guid.NewGuid(), amount = 15m }, "closed-add");
        using var reverse = await SendAsync(owner, $"{path}/{entry.Entry.Id}/reverse",
            new { entry.RowVersion, operationId = Guid.NewGuid(), reason = "Closed" }, "closed-reverse");
        (await CodeAsync(add)).ShouldBe("service_day_already_closed");
        (await CodeAsync(reverse)).ShouldBe("service_day_already_closed");
    }

    private async Task<(int Transactions, int Entries, int Accounts, int Shifts)> FinanceCountsAsync(AppDbContext db) =>
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token),
         await db.MoneyEntries.IgnoreQueryFilters().CountAsync(Token),
         await db.MoneyAccounts.IgnoreQueryFilters().CountAsync(Token),
         await db.Shifts.IgnoreQueryFilters().CountAsync(Token));

    private async Task<ServiceMachineDetails> CreateMachineAsync(HttpClient owner)
    {
        using var provider = await owner.PostAsJsonAsync("/api/v1/service-providers", new { name = "Operator" }, Token);
        provider.StatusCode.ShouldBe(HttpStatusCode.Created);
        var company = (await provider.Content.ReadFromJsonAsync<ServiceCompanyDetails>(Token)).ShouldNotBeNull();
        using var registered = await owner.PostAsJsonAsync($"/api/v1/service-providers/{company.Id}/machines",
            new { code = "M-01", displayName = "Terminal", initialBalance = 0m }, Token);
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await registered.Content.ReadFromJsonAsync<ServiceMachineDetails>(Token)).ShouldNotBeNull();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Token);
    }
}
