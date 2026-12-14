using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class ShippingModelTests
{
    [Fact]
    public void Operational_shipping_entities_are_filtered_and_ledger_entities_are_append_only()
    {
        using var db = TestDbContext.Create();
        var entities = db.Model.GetEntityTypes().Where(entity => entity.ClrType.Namespace == typeof(ShippingOrder).Namespace).ToArray();

        entities.Length.ShouldBe(12);
        entities.Where(entity => typeof(IBranchOwned).IsAssignableFrom(entity.ClrType)).Count().ShouldBe(9);
        entities.ShouldAllBe(entity => (entity.GetQueryFilter() != null) == typeof(IBranchOwned).IsAssignableFrom(entity.ClrType));
        entities.Where(entity => typeof(IAppendOnly).IsAssignableFrom(entity.ClrType)).Select(entity => entity.ClrType.Name)
            .Order().ShouldBe(new[] { "CarrierEntry", "CarrierSettlement", "CarrierSettlementAllocation", "ShippingCustomerEffect", "ShippingEvent" });
        entities.SelectMany(entity => entity.GetForeignKeys()).ShouldAllBe(key => key.DeleteBehavior == DeleteBehavior.Restrict);
    }

    [Fact]
    public void Allocations_and_customer_entries_use_scoped_foreign_keys()
    {
        using var db = TestDbContext.Create();
        var allocations = db.Model.FindEntityType(typeof(CarrierSettlementAllocation))!.GetForeignKeys();
        allocations.Single(key => key.PrincipalEntityType.ClrType == typeof(CarrierSettlement))
            .Properties.Select(property => property.Name).ShouldBe(new[] { "SettlementId", "BranchId", "CompanyId" });
        allocations.Single(key => key.PrincipalEntityType.ClrType == typeof(ShippingOrder))
            .Properties.Select(property => property.Name).ShouldBe(new[] { "ShippingOrderId", "BranchId", "CompanyId" });
        var ledger = db.Model.FindEntityType(typeof(CustomerEntry))!;
        ledger.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(ShippingCustomerEffect))
            .Properties.Select(property => property.Name).ShouldBe(new[] { "ShippingEffectId", "CustomerId", "BranchId" });
    }

    [Fact]
    public void The_shipping_migration_is_additive_and_leaves_legacy_activity_unassigned()
    {
        using var db = TestDbContext.Create();
        var migrator = db.GetService<IMigrator>();
        var upgrade = migrator.GenerateScript("AddWebPromotionReturnHistory", "AddShippingSettlementSchema");

        upgrade.ShouldContain("CREATE TABLE [ShippingOrders]");
        upgrade.ShouldContain("CREATE TABLE [CarrierEntries]");
        upgrade.ShouldContain("ADD [ShippingEffectId] bigint NULL");
        upgrade.ShouldNotContain("DROP TABLE");
        upgrade.ShouldNotContain("DROP COLUMN");
        upgrade.ShouldNotContain("INSERT INTO [ShippingOrders]");
        upgrade.ShouldNotContain("INSERT INTO [CarrierEntries]");
        upgrade.ShouldNotContain("UPDATE [SaleInvoices]");
        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }
}
