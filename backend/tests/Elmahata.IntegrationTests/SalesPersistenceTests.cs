using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class SalesPersistenceTests : DatabaseTest
{
    public SalesPersistenceTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Customer_directory_is_shared_but_balances_follow_the_current_branch()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var first = new Branch { Name = "First" };
        var second = new Branch { Name = "Second" };
        var customer = NewCustomer();
        context.AddRange(first, second, customer);
        await context.SaveChangesAsync(Token);

        context.CustomerBranchBalances.AddRange(
            new CustomerBranchBalance { CustomerId = customer.Id, BranchId = first.Id, Balance = 10m },
            new CustomerBranchBalance { CustomerId = customer.Id, BranchId = second.Id, Balance = 20m });
        await context.SaveChangesAsync(Token);

        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = first.Id;

        (await context.Customers.CountAsync(Token)).ShouldBe(1);
        (await context.CustomerBranchBalances.AsNoTracking().SingleAsync(Token)).Balance.ShouldBe(10m);

        Factory.CurrentUser.HasAllBranchAccess = true;

        (await context.CustomerBranchBalances.CountAsync(Token)).ShouldBe(2);
    }

    [Fact]
    public async Task Normalized_phone_is_unique_across_the_company()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Customers.Add(NewCustomer());
        await context.SaveChangesAsync(Token);

        context.Customers.Add(NewCustomer());
        await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Token));
    }

    [Fact]
    public async Task A_sale_cannot_use_another_branchs_shift()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "First" };
        var other = new Branch { Name = "Second" };
        var staff = new User { FullName = "Owner", UserName = "owner", UserType = UserType.Owner };
        context.AddRange(branch, other, staff);
        await context.SaveChangesAsync(Token);

        var terminal = new Terminal { BranchId = branch.Id, Name = "Cashier", MachineKey = "sales-test" };
        context.Terminals.Add(terminal);
        await context.SaveChangesAsync(Token);

        var shift = Shift.Open(branch.Id, terminal.Id, staff.Id, Factory.Clock.UtcNow, 0m);
        context.Shifts.Add(shift);
        await context.SaveChangesAsync(Token);

        context.SaleInvoices.Add(new SaleInvoice
        {
            BranchId = other.Id,
            ShiftId = shift.Id,
            PostedById = staff.Id,
            PostedAtUtc = Factory.Clock.UtcNow,
            Number = "S-0001",
        });

        var failure = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Token));
        failure.InnerException!.Message.ShouldContain("FK_SaleInvoices_Shifts_ShiftId_BranchId");
    }

    [Fact]
    public async Task Customer_ledger_is_append_only()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // A tracked ledger row is rejected by the guard before any update is sent to SQL.
        var entry = new CustomerEntry { Id = 1, CustomerId = 1, BranchId = 1 };
        context.Attach(entry);
        context.Entry(entry).Property(item => item.BalanceAfter).CurrentValue = 100m;

        var failure = await Should.ThrowAsync<InvalidOperationException>(() => context.SaveChangesAsync(Token));
        failure.Message.ShouldBe("CustomerEntry is append only and cannot be changed or deleted.");
    }

    private static Customer NewCustomer() => new()
    {
        FullName = "Test Customer",
        SearchName = "test customer",
        Phone = "01012345678",
        NormalizedPhone = "+201012345678",
    };
}
