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
public sealed class ServiceDirectoryTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private const string Companies = "/api/v1/service-providers";
    private const string Machines = "/api/v1/service-machines";

    [Fact]
    public async Task Normalized_company_names_and_machine_codes_are_unique_and_opening_is_audited()
    {
        using var owner = await OwnerClientAsync();
        var company = await CreateAsync(owner, "  Operator  ");
        company.Name.ShouldBe("Operator");
        using var duplicate = await owner.PostAsJsonAsync(Companies, new { name = "OPERATOR" }, Token);
        (await CodeAsync(duplicate)).ShouldBe("service_company_name_taken");

        var machine = await RegisterAsync(owner, company.Id, " m-01 ");
        var another = await CreateAsync(owner, "Another operator");
        using var duplicateCode = await owner.PostAsJsonAsync($"{Companies}/{another.Id}/machines",
            new { code = "M-01", displayName = "Duplicate", initialBalance = 0m }, Token);
        (await CodeAsync(duplicateCode)).ShouldBe("service_machine_code_taken");

        var correctionPath = $"{Machines}/{machine.Id}/opening-balance/correct";
        using var corrected = await owner.PostAsJsonAsync(correctionPath,
            new { machine.RowVersion, initialBalance = 25.65m, reason = "Count corrected" }, Token);
        corrected.StatusCode.ShouldBe(HttpStatusCode.OK);
        var current = (await corrected.Content.ReadFromJsonAsync<ServiceMachineDetails>(Token)).ShouldNotBeNull();
        current.InitialBalance.ShouldBe(25.65m);
        current.RowVersion.SequenceEqual(machine.RowVersion).ShouldBeFalse();

        using var stale = await owner.PostAsJsonAsync(correctionPath,
            new { machine.RowVersion, initialBalance = 60m, reason = "Stale request" }, Token);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var log = (await RecordsAsync(ActivityActions.ServiceMachineOpeningCorrected)).ShouldHaveSingleItem();
        log.BranchId.ShouldBe(company.BranchId);
        log.Reason.ShouldBe("Count corrected");
    }

    [Fact]
    public async Task Retirement_requires_a_zero_close_and_stopped_directory_records_remain_readable()
    {
        using var owner = await OwnerClientAsync();
        var company = await CreateAsync(owner, "Operator");
        var machine = await RegisterAsync(owner, company.Id, "M-01");
        var request = new { machine.RowVersion, retiredOn = machine.StartDate, reason = "Replaced by another device" };
        var retirePath = $"{Machines}/{machine.Id}/retire";
        using var missing = await owner.PostAsJsonAsync(retirePath, request, Token);
        (await CodeAsync(missing)).ShouldBe("service_retirement_requires_zero_close");

        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actor = await db.ServiceMachines.IgnoreQueryFilters().Where(row => row.Id == machine.Id)
                .Select(row => row.CreatedById).SingleAsync(Token);
            var operation = new ServiceOperation
            {
                BranchId = machine.BranchId, MachineId = machine.Id, OperationId = Guid.NewGuid(),
                Kind = ServiceOperationKind.CloseDay, BusinessDate = machine.StartDate,
                ActorId = actor, RecordedAtUtc = Factory.Clock.UtcNow,
                ProviderNameSnapshot = company.Name, MachineNameSnapshot = machine.DisplayName,
            };
            db.ServiceOperations.Add(operation);
            await db.SaveChangesAsync(Token);
            db.ServiceDayClosures.Add(new ServiceDayClosureRevision
            {
                BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = operation.Id,
                BusinessDate = machine.StartDate, Revision = 1,
            });
            await db.SaveChangesAsync(Token);
        }

        using var retired = await owner.PostAsJsonAsync(retirePath, request, Token);
        retired.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var disabled = await owner.PostAsJsonAsync($"{Companies}/{company.Id}/disable",
            new { company.RowVersion, reason = "Provider discontinued" }, Token);
        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var read = await owner.GetAsync($"{Machines}/{machine.Id}", Token);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var listing = await owner.GetAsync($"{Companies}/{company.Id}/machines", Token);
        (await BodyAsync(listing)).GetProperty("totalCount").GetInt32().ShouldBe(0);
        using var history = await owner.GetAsync($"{Companies}/{company.Id}/machines?includeInactive=true", Token);
        (await BodyAsync(history)).GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Company_disable_and_machine_registration_cannot_both_succeed()
    {
        using var owner = await OwnerClientAsync();
        var company = await CreateAsync(owner, "Operator");
        var register = owner.PostAsJsonAsync($"{Companies}/{company.Id}/machines",
            new { code = "M-01", displayName = "Terminal", initialBalance = 0m }, Token);
        var disable = owner.PostAsJsonAsync($"{Companies}/{company.Id}/disable",
            new { company.RowVersion, reason = "Provider discontinued" }, Token);
        await Task.WhenAll(register, disable);
        using var registration = await register;
        using var stopping = await disable;
        new[] { registration.StatusCode, stopping.StatusCode }.Count(status =>
            status is HttpStatusCode.Created or HttpStatusCode.OK).ShouldBe(1);
        if (registration.StatusCode == HttpStatusCode.Created)
            (await CodeAsync(stopping)).ShouldBe("service_company_has_active_machines");
        else
            (await CodeAsync(registration)).ShouldBe("service_company_stopped");
    }

    private async Task<ServiceCompanyDetails> CreateAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(Companies, new { name }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ServiceCompanyDetails>(Token)).ShouldNotBeNull();
    }

    private async Task<ServiceMachineDetails> RegisterAsync(HttpClient client, long companyId, string code)
    {
        using var response = await client.PostAsJsonAsync($"{Companies}/{companyId}/machines",
            new { code, displayName = "Terminal", initialBalance = 0m }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ServiceMachineDetails>(Token)).ShouldNotBeNull();
    }
}
