using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Terminals;
using Elmahata.UnitTests.Fakes;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class AuditInterceptorTests
{
    private static readonly DateTime Earlier = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_entity_gets_its_creation_fields()
    {
        using var context = TestDbContext.Create(BranchUser());
        var branch = new Branch { Name = "A", CreatedById = 99, CreatedAtUtc = Earlier };
        context.Add(branch);

        context.SaveChanges();

        branch.CreatedAtUtc.ShouldBe(TestDbContext.Now);
        branch.CreatedById.ShouldBe(7);
        branch.UpdatedAtUtc.ShouldBeNull();
    }

    [Fact]
    public async Task Asynchronous_save_is_audited_too()
    {
        await using var context = TestDbContext.Create(BranchUser());
        var branch = new Branch { Name = "A" };
        context.Add(branch);

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        branch.CreatedAtUtc.ShouldBe(TestDbContext.Now);
    }

    [Fact]
    public void Changed_entity_gets_update_fields_and_keeps_creation_fields()
    {
        using var context = TestDbContext.Create(BranchUser());
        var branch = new Branch { Id = 1, Name = "A", CreatedAtUtc = Earlier, CreatedById = 1 };
        context.Attach(branch);
        branch.Name = "B";
        branch.CreatedById = 99;

        context.SaveChanges();

        branch.UpdatedAtUtc.ShouldBe(TestDbContext.Now);
        branch.UpdatedById.ShouldBe(7);
        branch.CreatedById.ShouldBe(1);
        branch.CreatedAtUtc.ShouldBe(Earlier);
    }

    [Fact]
    public void Missing_branch_is_taken_from_the_current_user()
    {
        using var context = TestDbContext.Create(BranchUser());
        var terminal = new Terminal { Name = "Cashier 1" };
        context.Add(terminal);

        context.SaveChanges();

        terminal.BranchId.ShouldBe(3);
    }

    [Fact]
    public void System_operation_keeps_the_stated_branch()
    {
        using var context = TestDbContext.Create();
        var terminal = new Terminal { Name = "Cashier 1", BranchId = 5 };
        context.Add(terminal);

        context.SaveChanges();

        terminal.BranchId.ShouldBe(5);
    }

    [Fact]
    public void Data_without_any_branch_is_rejected()
    {
        using var context = TestDbContext.Create();
        context.Add(new Terminal { Name = "Cashier 1" });

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Branch_user_cannot_write_to_another_branch()
    {
        using var context = TestDbContext.Create(BranchUser());
        context.Add(new Terminal { Name = "Cashier 1", BranchId = 4 });

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void User_with_all_branch_access_can_write_to_any_branch()
    {
        var owner = new FakeCurrentUser { IsAuthenticated = true, UserId = 1, HasAllBranchAccess = true };
        using var context = TestDbContext.Create(owner);
        context.Add(new Terminal { Name = "Cashier 1", BranchId = 4 });

        Should.NotThrow(() => context.SaveChanges());
    }

    [Fact]
    public void Every_auditable_table_uses_the_shared_base_type()
    {
        var auditable = typeof(AuditableEntity).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(AuditableEntity)))
            .Select(type => type.Name)
            .Order()
            .ToArray();

        auditable.ShouldBe(new[]
        {
            "Branch", "Brand", "Category", "Customer", "CustomerAccount", "CustomerPayment",
            "Exchange", "ImportBatch", "PaymentMethod", "PrintProfile", "Product", "ProductUnit",
            "ProductVariant", "PurchaseInvoice", "PurchaseReturn", "SaleInvoice", "SaleReturn",
            "Shift", "ShippingCompany", "StockCount", "Supplier", "SupplierIdentity", "SupplierPayment", "Terminal",
            "User", "VariantAttribute", "VariantAttributeValue",
        });
    }

    private static FakeCurrentUser BranchUser() =>
        new() { IsAuthenticated = true, UserId = 7, BranchId = 3 };
}
