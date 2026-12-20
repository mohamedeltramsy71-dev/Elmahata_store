using Elmahata.Domain.Common;
using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public sealed class ServiceProviderModelTests
{
    [Fact]
    public void All_service_tables_are_branch_scoped_with_restricted_foreign_keys()
    {
        using var db = TestDbContext.Create();
        var entities = db.Model.GetEntityTypes()
            .Where(entity => entity.ClrType.Namespace == typeof(ServiceCompany).Namespace).ToArray();

        entities.Length.ShouldBe(5);
        entities.ShouldAllBe(entity => typeof(IBranchOwned).IsAssignableFrom(entity.ClrType)
            && entity.GetQueryFilter() != null);
        entities.SelectMany(entity => entity.GetForeignKeys())
            .ShouldAllBe(key => key.DeleteBehavior == DeleteBehavior.Restrict);
        entities.Where(entity => typeof(IAppendOnly).IsAssignableFrom(entity.ClrType))
            .Select(entity => entity.ClrType.Name).Order()
            .ShouldBe(new[] { nameof(ServiceDayClosureRevision), nameof(ServiceOperation), nameof(ServiceTopUp) });
    }

    [Fact]
    public void Migration_adds_only_service_tables_and_persists_the_computed_amount()
    {
        using var db = TestDbContext.Create();
        var migrator = db.GetService<IMigrator>();
        var upgrade = migrator.GenerateScript("AddShipmentReturnInspection", "AddServiceProviderSchema");

        foreach (var table in new[] { "ServiceProviders", "ServiceMachines", "ServiceOperations", "ServiceTopUps", "ServiceDayClosures" })
        {
            upgrade.ShouldContain($"CREATE TABLE [{table}]");
        }

        upgrade.ShouldContain("AS CONVERT(decimal(18,2), [OpeningBalance] + [NetTopUps] - [ClosingBalance]) PERSISTED");
        upgrade.ShouldNotContain("ALTER TABLE");
        upgrade.ShouldNotContain("DROP TABLE");
        upgrade.ShouldNotContain("INSERT INTO [Service");
        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }
}
