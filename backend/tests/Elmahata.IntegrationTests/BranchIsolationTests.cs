using Elmahata.Application.Abstractions;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Terminals;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class BranchIsolationTests : DatabaseTest
{
    public BranchIsolationTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Branch_user_reads_only_the_own_branch()
    {
        var firstBranchId = await AddTwoBranchesWithTerminalsAsync(TestContext.Current.CancellationToken);
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = firstBranchId;

        var names = await ReadTerminalNamesAsync(TestContext.Current.CancellationToken);

        names.ShouldHaveSingleItem().ShouldBe("Cashier A");
    }

    [Fact]
    public async Task User_with_all_branch_access_reads_every_branch()
    {
        await AddTwoBranchesWithTerminalsAsync(TestContext.Current.CancellationToken);
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.HasAllBranchAccess = true;

        var names = await ReadTerminalNamesAsync(TestContext.Current.CancellationToken);

        names.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Anonymous_user_reads_no_branch_data()
    {
        await AddTwoBranchesWithTerminalsAsync(TestContext.Current.CancellationToken);

        var names = await ReadTerminalNamesAsync(TestContext.Current.CancellationToken);

        names.ShouldBeEmpty();
    }

    // Written as a system operation, which states the branch explicitly.
    private async Task<int> AddTwoBranchesWithTerminalsAsync(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var first = new Branch { Name = "A" };
        var second = new Branch { Name = "B" };
        context.Branches.AddRange(first, second);
        await context.SaveChangesAsync(cancellationToken);

        context.Terminals.AddRange(
            new Terminal { BranchId = first.Id, Name = "Cashier A", MachineKey = "machine-a" },
            new Terminal { BranchId = second.Id, Name = "Cashier B", MachineKey = "machine-b" });
        await context.SaveChangesAsync(cancellationToken);

        return first.Id;
    }

    private async Task<List<string>> ReadTerminalNamesAsync(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider
            .GetRequiredService<IAppDbContext>()
            .Terminals
            .Select(terminal => terminal.Name)
            .ToListAsync(cancellationToken);
    }
}
