using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Printing;
using Elmahata.Infrastructure;
using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Seeding;
using Elmahata.Infrastructure.Security;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class DatabaseSeederTests : DatabaseTest
{
    private static readonly string[] StarterNames = ["اللون", "المقاس", "الموديل", "السعة"];
    private static readonly string[] StarterPaymentMethodNames = ["نقدي", "فودافون كاش", "إنستا باي"];

    public DatabaseSeederTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Shipping_seed_repairs_defaults_and_preserves_local_changes()
    {
        var token = TestContext.Current.CancellationToken;
        await SeedAsync(token);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cairo = await db.Governorates.SingleAsync(row => row.Code == "CAIRO", token);
        cairo.IsActive = false;
        var settlement = await db.DocumentSequences.SingleAsync(row => row.DocType == DocumentType.CarrierSettlement, token);
        settlement.LastNumber = 7;
        db.Branches.Add(new Branch { Name = "Second shipping branch" });
        await db.SaveChangesAsync(token);
        await db.Governorates.Where(row => row.Code == "ASWAN").ExecuteDeleteAsync(token);

        await SeedAsync(token);
        await SeedAsync(token);
        db.ChangeTracker.Clear();

        (await db.Governorates.CountAsync(token)).ShouldBe(27);
        (await db.Governorates.SingleAsync(row => row.Code == "CAIRO", token)).IsActive.ShouldBeFalse();
        var numbers = await db.DocumentSequences.Where(row => row.DocType == DocumentType.CarrierSettlement)
            .OrderBy(row => row.BranchId).ToListAsync(token);
        numbers.ShouldAllBe(row => row.Prefix == "CS" && row.Year == 0);
        numbers.Select(row => row.LastNumber).ShouldBe(new long[] { 7, 0 });

        (await CashierHasAsync("CarrierSettlements.Create", token)).ShouldBeFalse();
        var permission = await db.Permissions.SingleAsync(row => row.Code == "ShippingOrders.AssignRefusalLoss", token);
        permission.IsOwnerOnly.ShouldBeTrue();
        (await db.RolePermissions.AnyAsync(link => link.Role.Name == SystemRoles.Owner
            && link.Permission.Code == "CarrierSettlements.Reverse", token)).ShouldBeTrue();
    }

    [Fact]
    public async Task Finance_seed_repairs_missing_defaults_without_resetting_or_activating_branches()
    {
        var token = TestContext.Current.CancellationToken;
        await SeedAsync(token);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var main = await db.Branches.SingleAsync(token);
        db.Branches.Add(new Branch { Name = "Second" });
        var sequence = await db.DocumentSequences.SingleAsync(s => s.DocType == DocumentType.MoneyTransaction, token);
        sequence.LastNumber = 71;
        await db.SaveChangesAsync(token);
        await db.DocumentSequences.Where(s => s.DocType == DocumentType.PayrollRun).ExecuteDeleteAsync(token);
        await db.ExpenseCategories.IgnoreQueryFilters().Where(c => c.SystemKind == ExpenseKind.Salary).ExecuteDeleteAsync(token);

        await SeedAsync(token);
        await SeedAsync(token);
        db.ChangeTracker.Clear();
        var categories = await db.ExpenseCategories.IgnoreQueryFilters().ToListAsync(token);
        categories.Count.ShouldBe(4);
        foreach (int id in await db.Branches.Select(b => b.Id).ToListAsync(token))
        {
            categories.Where(c => c.BranchId == id && c.IsActive).Select(c => c.SystemKind).ToArray()
                .ShouldBe(new ExpenseKind?[] { ExpenseKind.TransferFee, ExpenseKind.Salary }, ignoreOrder: true);
            var numbers = await db.DocumentSequences.Where(s => s.BranchId == id && s.Year == 0).ToListAsync(token);
            numbers.Single(s => s.DocType == DocumentType.MoneyTransaction).LastNumber.ShouldBe(id == main.Id ? 71L : 0L);
            numbers.Single(s => s.DocType == DocumentType.PayrollRun).Prefix.ShouldBe("PAY");
        }

        (await db.FinanceActivations.IgnoreQueryFilters().AnyAsync(token)).ShouldBeFalse();
        (await db.MoneyAccounts.IgnoreQueryFilters().AnyAsync(token)).ShouldBeFalse();
        (await CashierHasAsync("Payroll.Pay", token)).ShouldBeFalse();
        (await db.RolePermissions.AnyAsync(link => link.Role.Name == SystemRoles.Owner
            && link.Permission.Code == "Payroll.Pay", token)).ShouldBeTrue();
    }


    [Fact]
    public async Task Seeding_creates_the_foundation_data()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await SeedAsync(cancellationToken);

        (await CountAsync(cancellationToken)).ShouldBe(ExpectedFoundationCounts(users: 1, userRoles: 2));
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = await context.Users.SingleAsync(cancellationToken);
        owner.UserName.ShouldBe("owner");
        owner.MustChangePassword.ShouldBeTrue();
        scope.ServiceProvider
            .GetRequiredService<IPasswordHasher>()
            .Verify(Factory.OwnerPassword, owner.PasswordHash!)
            .ShouldBeTrue();
        var label = await context.PrintProfiles
            .IgnoreQueryFilters()
            .SingleAsync(profile => profile.Kind == PrintKind.BarcodeLabel, cancellationToken);
        label.WidthMm.ShouldBe(32);
        label.HeightMm.ShouldBe(25);
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(cancellationToken);
        var first = await CountAsync(cancellationToken);
        var firstHash = await ReadOwnerHashAsync(cancellationToken);

        await SeedAsync(cancellationToken);

        (await CountAsync(cancellationToken)).ShouldBe(first);
        (await ReadOwnerHashAsync(cancellationToken)).ShouldBe(firstHash);
    }

    [Fact]
    public async Task Removed_cashier_permission_stays_removed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(cancellationToken);
        await using (var scope = CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>()
                .RolePermissions
                .Where(link => link.Role.Name == "Cashier" && link.Permission.Code == "Printing.Use")
                .ExecuteDeleteAsync(cancellationToken);
        }

        await SeedAsync(cancellationToken);

        (await CashierHasAsync("Printing.Use", cancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task New_permission_is_granted_to_the_cashier()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(cancellationToken);

        // Deleting the permission makes it new for the next run.
        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.RolePermissions
                .Where(link => link.Permission.Code == "Printing.Use")
                .ExecuteDeleteAsync(cancellationToken);
            await context.Permissions
                .Where(permission => permission.Code == "Printing.Use")
                .ExecuteDeleteAsync(cancellationToken);
        }

        await SeedAsync(cancellationToken);

        (await CashierHasAsync("Printing.Use", cancellationToken)).ShouldBeTrue();
    }

    [Fact]
    public async Task Missing_owner_fails_when_required_and_saves_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var seeder = CreateSeederWithoutOwner(scope);

        await Should.ThrowAsync<InvalidOperationException>(
            () => seeder.SeedAsync(requireOwner: true, cancellationToken));

        (await CountAsync(cancellationToken)).ShouldBe(new Counts(0, 0, 0, 0, 0, 0, 0, 0));
    }

    [Fact]
    public async Task Missing_owner_is_allowed_when_not_required()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var seeder = CreateSeederWithoutOwner(scope);

        await seeder.SeedAsync(requireOwner: false, cancellationToken);

        (await CountAsync(cancellationToken)).ShouldBe(ExpectedFoundationCounts(users: 0, userRoles: 0));
    }

    [Fact]
    public async Task Seeding_gives_every_branch_its_missing_sequences()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(cancellationToken);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Branches.Add(new Branch { Name = "Second" });
        await context.SaveChangesAsync(cancellationToken);
        await context.DocumentSequences
            .Where(sequence => sequence.DocType == DocumentType.StockCount)
            .ExecuteDeleteAsync(cancellationToken);

        await SeedAsync(cancellationToken);

        var perBranch = await context.DocumentSequences
            .GroupBy(sequence => sequence.BranchId)
            .Select(group => group.Count())
            .ToListAsync(cancellationToken);
        var expected = DefaultDocumentSequences.Prefixes.Count;
        perBranch.Count.ShouldBe(2);
        perBranch.ShouldAllBe(count => count == expected);
    }

    [Fact]
    public async Task Starter_attributes_are_added_once()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await SeedAsync(cancellationToken);
        await SeedAsync(cancellationToken);

        (await ReadAttributeNamesAsync(cancellationToken)).ShouldBe(StarterNames);
    }

    [Fact]
    public async Task Starter_attributes_are_not_added_to_the_owners_list()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            context.VariantAttributes.Add(new VariantAttribute { Name = "الخامة", IsActive = false });
            await context.SaveChangesAsync(cancellationToken);
        }

        await SeedAsync(cancellationToken);

        (await ReadAttributeNamesAsync(cancellationToken))
            .ShouldHaveSingleItem()
            .ShouldBe("الخامة");
    }

    [Fact]
    public async Task Starter_payment_methods_are_added_once()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await SeedAsync(cancellationToken);
        await SeedAsync(cancellationToken);

        (await ReadPaymentMethodNamesAsync(cancellationToken)).ShouldBe(StarterPaymentMethodNames);
    }

    [Fact]
    public async Task System_cash_is_added_without_readding_starter_wallets_when_table_is_not_empty()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            context.PaymentMethods.Add(new PaymentMethod
            {
                Name = "محفظة خاصة",
                Kind = PaymentMethodKind.Wallet,
                DisplayOrder = 5,
            });
            await context.SaveChangesAsync(cancellationToken);
        }

        await SeedAsync(cancellationToken);

        (await ReadPaymentMethodNamesAsync(cancellationToken))
            .ShouldBe(new[] { "نقدي", "محفظة خاصة" });
    }

    private static DatabaseSeeder CreateSeederWithoutOwner(AsyncServiceScope scope) => new(
        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
        new Pbkdf2PasswordHasher(),
        new ConfigurationBuilder().Build(),
        NullLogger<DatabaseSeeder>.Instance);

    private Task SeedAsync(CancellationToken cancellationToken) =>
        Factory.Services.InitializeDatabaseAsync(
            applyMigrations: false,
            requireOwner: true,
            cancellationToken);

    private static Counts ExpectedFoundationCounts(int users, int userRoles) => new(
        Branches: 1,
        Permissions: PermissionCatalog.All.Count,
        Roles: 3,
        RolePermissions: PermissionCatalog.All.Count + SystemRoles.CashierPermissions.Count,
        PrintProfiles: 2,
        Settings: 5,
        Users: users,
        UserRoles: userRoles);

    private async Task<Counts> CountAsync(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return new Counts(
            await context.Branches.CountAsync(cancellationToken),
            await context.Permissions.CountAsync(cancellationToken),
            await context.Roles.CountAsync(cancellationToken),
            await context.RolePermissions.CountAsync(cancellationToken),
            await context.PrintProfiles.IgnoreQueryFilters().CountAsync(cancellationToken),
            await context.AppSettings.IgnoreQueryFilters().CountAsync(cancellationToken),
            await context.Users.CountAsync(cancellationToken),
            await context.UserRoles.CountAsync(cancellationToken));
    }

    private async Task<List<string>> ReadAttributeNamesAsync(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .VariantAttributes
            .OrderBy(attribute => attribute.DisplayOrder)
            .Select(attribute => attribute.Name)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<string>> ReadPaymentMethodNamesAsync(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .PaymentMethods
            .OrderBy(method => method.DisplayOrder)
            .Select(method => method.Name)
            .ToListAsync(cancellationToken);
    }

    private async Task<string?> ReadOwnerHashAsync(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Users
            .Select(user => user.PasswordHash)
            .SingleAsync(cancellationToken);
    }

    private async Task<bool> CashierHasAsync(string code, CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .RolePermissions
            .AnyAsync(
                link => link.Role.Name == "Cashier" && link.Permission.Code == code,
                cancellationToken);
    }

    private sealed record Counts(
        int Branches,
        int Permissions,
        int Roles,
        int RolePermissions,
        int PrintProfiles,
        int Settings,
        int Users,
        int UserRoles);
}
