using Elmahata.Application.Abstractions;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Domain.ServiceProviders;
using Elmahata.Domain.Shipping;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ServiceProviderSchemaTests(ApiFactory factory) : DatabaseTest(factory)
{
    private static readonly DateOnly BusinessDate = new(2026, 12, 20);

    [Fact]
    public async Task Staff_cannot_write_a_company_outside_their_branch()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (company, otherBranch, _) = await ArrangeAsync(db, token);
        Factory.CurrentUser.HasAllBranchAccess = false;
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = otherBranch;

        (await db.ServiceProviders.AnyAsync(token)).ShouldBeFalse();
        company.Name = "Changed";
        await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
    }

    [Fact]
    public async Task Machine_dates_and_operation_history_are_immutable()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (company, _, actor) = await ArrangeAsync(db, token);
        var machine = Machine(company, "A1");
        db.Add(machine);
        await db.SaveChangesAsync(token);

        var locks = scope.ServiceProvider.GetRequiredService<IServiceProviderRowLocks>();
        await Should.ThrowAsync<InvalidOperationException>(() => locks.MachineAsync(company.BranchId, machine.Id, token));
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await locks.CompanyAsync(company.BranchId, company.Id, false, token);
        await locks.MachineAsync(company.BranchId, machine.Id, token);
        await locks.ClosuresAsync(company.BranchId, machine.Id, [BusinessDate], token);

        var operation = Operation(machine, actor, ServiceOperationKind.TopUp);
        db.Add(operation);
        await db.SaveChangesAsync(token);
        machine.StartDate = BusinessDate.AddDays(-1);
        await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        db.Entry(machine).State = EntityState.Unchanged;

        machine.InitialBalance = 45m;
        await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        db.Entry(machine).State = EntityState.Unchanged;

        operation.BusinessDate = BusinessDate.AddDays(1);
        await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
    }

    [Fact]
    public async Task Fresh_database_can_persist_a_machine_day_and_compute_consumption()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (company, otherBranch, actor) = await ArrangeAsync(db, token);
        var machine = Machine(company, "A1");
        db.Add(machine);
        await db.SaveChangesAsync(token);
        machine.RowVersion.Length.ShouldBe(8);
        var topUp = Operation(machine, actor, ServiceOperationKind.TopUp);
        var close = Operation(machine, actor, ServiceOperationKind.CloseDay);
        db.AddRange(topUp, close);
        await db.SaveChangesAsync(token);
        db.Add(new ServiceTopUp
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = topUp.Id,
            BusinessDate = BusinessDate, LineNo = 1, SignedAmount = 500m,
        });
        var day = new ServiceDayClosureRevision
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = close.Id, BusinessDate = BusinessDate,
            Revision = 1, OpeningBalance = 1000m, NetTopUps = 500m, ClosingBalance = 400m,
        };
        db.Add(day);
        await db.SaveChangesAsync(token);
        day.ConsumedAmount.ShouldBe(1100m);

        Factory.CurrentUser.HasAllBranchAccess = false;
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = otherBranch;
        (await db.ServiceDayClosures.AnyAsync(token)).ShouldBeFalse();
        Factory.CurrentUser.BranchId = machine.BranchId;
        (await db.ServiceDayClosures.SingleAsync(token)).ConsumedAmount.ShouldBe(1100m);
    }

    [Fact]
    public async Task Machine_cannot_reference_a_company_from_a_different_branch()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (company, otherBranch, _) = await ArrangeAsync(db, token);
        var machine = Machine(company, "A1");
        machine.BranchId = otherBranch;
        db.Add(machine);

        var failure = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        var sql = failure.InnerException.ShouldBeOfType<SqlException>();
        sql.Number.ShouldBe(547);
        sql.Message.ShouldContain("FK_ServiceMachines_ServiceProviders");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Day_rows_cannot_reference_operations_on_another_machine(bool testTopUp)
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (company, _, actor) = await ArrangeAsync(db, token);
        var first = Machine(company, "A1");
        var other = Machine(company, "A2");
        db.AddRange(first, other);
        await db.SaveChangesAsync(token);
        var operation = Operation(first, actor, testTopUp ? ServiceOperationKind.TopUp : ServiceOperationKind.CloseDay);
        db.Add(operation);
        await db.SaveChangesAsync(token);

        if (testTopUp)
        {
            db.Add(new ServiceTopUp
            {
                BranchId = other.BranchId, MachineId = other.Id, OperationRowId = operation.Id,
                BusinessDate = BusinessDate, LineNo = 1, SignedAmount = 10m,
            });
        }
        else
        {
            db.Add(new ServiceDayClosureRevision
            {
                BranchId = other.BranchId, MachineId = other.Id, OperationRowId = operation.Id,
                BusinessDate = BusinessDate, Revision = 1, OpeningBalance = 10m, ClosingBalance = 10m,
            });
        }

        var failure = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        var sql = failure.InnerException.ShouldBeOfType<SqlException>();
        sql.Number.ShouldBe(547);
        sql.Message.ShouldContain(testTopUp ? "FK_ServiceTopUps_ServiceOperations" : "FK_ServiceDayClosures_ServiceOperations");
    }

    [Fact]
    public async Task Upgrade_from_group_seven_retains_shipping_data_and_starts_with_empty_services()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_Services_{Guid.NewGuid():N}_Test",
            Pooling = false,
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options, new TestCurrentUser { HasAllBranchAccess = true });

        try
        {
            await db.GetService<IMigrator>().MigrateAsync("AddShipmentReturnInspection", token);
            var shipping = new ShippingCompany { Name = "Existing carrier", NormalizedName = "EXISTING CARRIER" };
            db.Add(shipping);
            await db.SaveChangesAsync(token);
            db.ChangeTracker.Clear();

            await db.Database.MigrateAsync(token);
            (await db.Database.GetPendingMigrationsAsync(token)).ShouldBeEmpty();
            (await db.ShippingCompanies.SingleAsync(token)).Name.ShouldBe("Existing carrier");
            (await db.ServiceProviders.AnyAsync(token)).ShouldBeFalse();
            (await db.ServiceMachines.AnyAsync(token)).ShouldBeFalse();
            (await db.ServiceOperations.AnyAsync(token)).ShouldBeFalse();
            (await db.ServiceTopUps.AnyAsync(token)).ShouldBeFalse();
            (await db.ServiceDayClosures.AnyAsync(token)).ShouldBeFalse();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private async Task<(ServiceCompany Company, int OtherBranchId, int ActorId)> ArrangeAsync(
        AppDbContext db, CancellationToken token)
    {
        Factory.CurrentUser.HasAllBranchAccess = true;
        var first = new Branch { Name = "Services branch" };
        var other = new Branch { Name = "Other branch" };
        var actor = new User { UserName = "service-tests", FullName = "Service tester", UserType = UserType.Owner };
        db.AddRange(first, other, actor);
        await db.SaveChangesAsync(token);
        var company = new ServiceCompany
        {
            BranchId = first.Id, Name = "فوري", NormalizedName = "فوري", CreatedById = actor.Id,
            CreatedAtUtc = Factory.Clock.UtcNow,
        };
        db.Add(company);
        await db.SaveChangesAsync(token);
        return (company, other.Id, actor.Id);
    }

    private static ServiceMachine Machine(ServiceCompany company, string code) => new()
    {
        BranchId = company.BranchId, ProviderId = company.Id, Code = code, NormalizedCode = code,
        DisplayName = code, StartDate = BusinessDate, InitialBalance = 1000m, CreatedById = company.CreatedById,
        CreatedAtUtc = company.CreatedAtUtc, LastActivityAtUtc = company.CreatedAtUtc,
    };

    private static ServiceOperation Operation(ServiceMachine machine, int actor, ServiceOperationKind kind) => new()
    {
        BranchId = machine.BranchId, MachineId = machine.Id, OperationId = Guid.NewGuid(), Kind = kind,
        BusinessDate = BusinessDate, ActorId = actor, RecordedAtUtc = machine.CreatedAtUtc,
        MachineNameSnapshot = machine.DisplayName, ProviderNameSnapshot = "فوري",
    };
}
