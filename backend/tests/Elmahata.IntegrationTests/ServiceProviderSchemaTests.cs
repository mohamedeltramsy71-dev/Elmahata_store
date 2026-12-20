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
    public async Task Reconciliation_identifies_a_mismatched_reversal_and_exposes_overdue_days_separately()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (company, _, actor) = await ArrangeAsync(db, token);
        var machine = Machine(company, "Audit");
        db.Add(machine);
        await db.SaveChangesAsync(token);
        var add = Operation(machine, actor, ServiceOperationKind.TopUp);
        var reverse = Operation(machine, actor, ServiceOperationKind.Reversal);
        reverse.Reason = "Wrong amount entered";
        var close = Operation(machine, actor, ServiceOperationKind.CloseDay);
        db.AddRange(add, reverse, close);
        await db.SaveChangesAsync(token);
        var original = new ServiceTopUp
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = add.Id,
            BusinessDate = BusinessDate, LineNo = 1, SignedAmount = 25m,
        };
        db.Add(original);
        await db.SaveChangesAsync(token);
        var reversal = new ServiceTopUp
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = reverse.Id,
            BusinessDate = BusinessDate, LineNo = 1, SignedAmount = -25m, ReversalOfId = original.Id,
        };
        db.AddRange(reversal, new ServiceDayClosureRevision
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = close.Id,
            BusinessDate = BusinessDate, Revision = 1, OpeningBalance = 1000m, ClosingBalance = 900m,
        });
        await db.SaveChangesAsync(token);

        var script = await ShippingReconciliationTests.ReadScriptAsync("ServiceReconcile.sql", token);
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = script.Replace("DECLARE @AsOfBusinessDate date = NULL;",
            "DECLARE @AsOfBusinessDate date = @ReviewDate;", StringComparison.Ordinal);
        command.Parameters.Add("ReviewDate", System.Data.SqlDbType.Date).Value = BusinessDate.AddDays(2).ToDateTime(TimeOnly.MinValue);

        await using (var clean = await command.ExecuteReaderAsync(token))
        {
            (await clean.ReadAsync(token)).ShouldBeFalse();
            (await clean.NextResultAsync(token)).ShouldBeTrue();
            (await clean.ReadAsync(token)).ShouldBeTrue();
            clean.GetInt64(1).ShouldBe(machine.Id);
            DateOnly.FromDateTime(clean.GetDateTime(2)).ShouldBe(BusinessDate.AddDays(1));
            clean.GetInt32(3).ShouldBe(1);
            (await clean.ReadAsync(token)).ShouldBeFalse();
        }

        // Rehearsal runs with the test database administrator, bypassing runtime write restrictions.
        await db.Database.ExecuteSqlAsync($"UPDATE dbo.ServiceTopUps SET SignedAmount = -24 WHERE Id = {reversal.Id}", token);
        var issues = new List<string>();
        await using var damaged = await command.ExecuteReaderAsync(token);
        while (await damaged.ReadAsync(token))
        {
            damaged.GetInt64(2).ShouldBe(machine.Id);
            issues.Add(damaged.GetString(0));
        }
        issues.ShouldBe(new[] { "closure_top_up_total", "invalid_reversal" });
    }

    [Fact]
    public async Task Restore_and_repeat_group_seven_upgrade_retains_shipping_data_and_starts_with_empty_services()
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
        var admin = new SqlConnectionStringBuilder(connection.ConnectionString) { InitialCatalog = "master" };
        await using var master = new SqlConnection(admin.ConnectionString);
        await master.OpenAsync(token);

        try
        {
            await db.GetService<IMigrator>().MigrateAsync("AddShipmentReturnInspection", token);
            var shipping = new ShippingCompany { Name = "Existing carrier", NormalizedName = "EXISTING CARRIER" };
            db.Add(shipping);
            await db.SaveChangesAsync(token);
            db.ChangeTracker.Clear();
            var originalMigrations = (await db.Database.GetAppliedMigrationsAsync(token)).ToArray();

            await using var folderCommand = master.CreateCommand();
            folderCommand.CommandText = """
                SELECT COALESCE(NULLIF(CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultBackupPath')), N''),
                                CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath')));
                """;
            var folder = await folderCommand.ExecuteScalarAsync(token) as string
                ?? throw new InvalidOperationException("SQL Server did not report a backup directory.");
            char separator = folder.Contains('/') ? '/' : '\\';
            var backup = $"{folder.TrimEnd('/', '\\')}{separator}{connection.InitialCatalog}-Group8-G.bak";
            var database = $"[{connection.InitialCatalog}]";

            await BackupCommandAsync($"BACKUP DATABASE {database} TO DISK = @backup WITH COPY_ONLY, CHECKSUM", backup);
            await BackupCommandAsync("RESTORE VERIFYONLY FROM DISK = @backup WITH CHECKSUM", backup);
            await AssertUpgradeAsync();

            await BackupCommandAsync($"RESTORE DATABASE {database} FROM DISK = @backup WITH REPLACE, CHECKSUM", backup);
            db.ChangeTracker.Clear();
            (await db.Database.GetAppliedMigrationsAsync(token)).ToArray().ShouldBe(originalMigrations);
            (await db.ShippingCompanies.SingleAsync(token)).Name.ShouldBe("Existing carrier");
            await AssertUpgradeAsync();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }

        async Task AssertUpgradeAsync()
        {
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
        async Task BackupCommandAsync(string statement, string backup)
        {
            await using var command = master.CreateCommand();
            command.CommandText = statement;
            command.CommandTimeout = 120;
            command.Parameters.Add("@backup", System.Data.SqlDbType.NVarChar, 4000).Value = backup;
            await command.ExecuteNonQueryAsync(token);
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
