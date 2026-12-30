using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Settings;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.UnitTests.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

/// <summary>Checks the database model. No database connection is opened.</summary>
public class AppDbContextModelTests
{
    [Fact]
    public void Model_builds_without_any_warning()
    {
        using var context = CreateContext();

        Should.NotThrow(() => context.Model);
    }

    [Fact]
    public void Model_contains_all_expected_tables()
    {
        using var context = CreateContext();

        var model = GetModel(context);
        model.GetEntityTypes().Count().ShouldBe(147);
        model.FindEntityType(typeof(WebCatalogImageVariant))!.GetQueryFilter().ShouldNotBeNull();
    }

    [Fact]
    public void Every_branch_owned_entity_is_filtered()
    {
        using var context = CreateContext();

        var branchOwned = GetModel(context)
            .GetEntityTypes()
            .Where(entity => typeof(IBranchOwned).IsAssignableFrom(entity.ClrType))
            .ToList();

        branchOwned.Count.ShouldBe(82);
        branchOwned.ShouldAllBe(entity => entity.GetQueryFilter() != null);
    }

    [Fact]
    public void Users_are_never_filtered()
    {
        using var context = CreateContext();

        GetModel(context).FindEntityType(typeof(User))!.GetQueryFilter().ShouldBeNull();
    }

    [Fact]
    public void Only_owned_children_are_deleted_with_their_parent()
    {
        using var context = CreateContext();

        var foreignKeys = GetModel(context)
            .GetEntityTypes()
            .SelectMany(entity => entity.GetForeignKeys())
            .ToList();

        var cascading = foreignKeys
            .Where(key => key.DeleteBehavior == DeleteBehavior.Cascade)
            .Select(key => key.DeclaringEntityType.ClrType.Name)
            .Order()
            .ToArray();

        cascading.ShouldBe(new[] { "BarcodeLabelSettings", "ReceiptSettings", "RolePermission", "WebCatalogImageVariant" });

        var variants = foreignKeys.Single(key => key.DeclaringEntityType.ClrType == typeof(WebCatalogImageVariant));
        variants.PrincipalEntityType.ClrType.ShouldBe(typeof(WebCatalogImageContent));
        variants.DeleteBehavior.ShouldBe(DeleteBehavior.Cascade);

        foreignKeys
            .Where(key => key.DeleteBehavior != DeleteBehavior.Cascade)
            .ShouldAllBe(key => key.DeleteBehavior == DeleteBehavior.Restrict);
    }

    [Fact]
    public void Global_setting_keys_are_unique_too()
    {
        using var context = CreateContext();

        var index = GetModel(context)
            .FindEntityType(typeof(AppSetting))!
            .GetIndexes()
            .Single(candidate => candidate.IsUnique);

        index.GetFilter().ShouldBeNull();
    }

    [Fact]
    public void Open_shifts_are_unique_per_cashier_and_terminal()
    {
        using var context = CreateContext();

        var indexes = GetModel(context)
            .FindEntityType(typeof(Shift))!
            .GetIndexes()
            .Where(index => index.IsUnique && index.GetFilter() == "[Status] = 1")
            .Select(index => index.Properties.Single().Name)
            .Order()
            .ToArray();

        indexes.ShouldBe(new[] { nameof(Shift.CashierId), nameof(Shift.TerminalId) });
    }

    private static IModel GetModel(AppDbContext context) =>
        context.GetService<IDesignTimeModel>().Model;

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .ConfigureWarnings(warnings => warnings.Default(WarningBehavior.Throw))
            .EnableServiceProviderCaching(false)
            .Options;

        return new AppDbContext(options, new FakeCurrentUser());
    }
}
