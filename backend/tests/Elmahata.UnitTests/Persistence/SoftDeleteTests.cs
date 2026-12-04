using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
using Elmahata.Infrastructure.Persistence.Interceptors;
using Elmahata.UnitTests.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class SoftDeleteTests
{
    private static readonly DateTime Earlier = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Removed_entity_is_marked_instead_of_deleted()
    {
        using var context = TestDbContext.Create(Staff());
        var account = Account();
        context.Attach(account);
        context.Remove(account);

        context.SaveChanges();

        context.Entry(account).State.ShouldBe(EntityState.Modified);
        account.IsDeleted.ShouldBeTrue();
        account.DeletedAtUtc.ShouldBe(TestDbContext.Now);
        account.UpdatedAtUtc.ShouldBe(TestDbContext.Now);
        account.UpdatedById.ShouldBe(7);
        account.CreatedAtUtc.ShouldBe(Earlier);
    }

    [Fact]
    public void Only_the_deletion_and_tracking_columns_are_written()
    {
        using var context = TestDbContext.Create(Staff());
        var account = Account();
        context.Attach(account);
        account.Email = "changed@example.com";
        context.Remove(account);

        context.SaveChanges();

        account.Email.ShouldBe("a@example.com");
        context.Entry(account).Properties
            .Where(property => property.IsModified)
            .Select(property => property.Metadata.Name)
            .Order()
            .ShouldBe(new[] { "DeletedAtUtc", "IsDeleted", "UpdatedAtUtc", "UpdatedById" });
    }

    [Fact]
    public async Task Asynchronous_save_soft_deletes_too()
    {
        await using var context = TestDbContext.Create(Staff());
        var account = Account();
        context.Attach(account);
        context.Remove(account);

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        account.IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void Loaded_dependent_of_a_required_relationship_stops_the_removal()
    {
        using var context = TestDbContext.Create(Staff());
        var account = Account();
        context.Attach(account);
        context.Attach(new CustomerPasswordReset { Id = 1, CustomerAccountId = account.Id });

        Should.Throw<InvalidOperationException>(() =>
        {
            context.Remove(account);
            context.SaveChanges();
        });
        account.IsDeleted.ShouldBeFalse();
    }

    [Theory]
    [InlineData(DeleteBehavior.Cascade)]
    [InlineData(DeleteBehavior.ClientSetNull)]
    public void Loaded_optional_dependent_stops_the_removal(DeleteBehavior behavior)
    {
        using var context = ShelfContext.Create(behavior);
        var shelf = new Shelf { Id = 1 };
        context.Attach(shelf);
        context.Attach(new Item { Id = 2, ShelfId = 1 });
        context.Remove(shelf);

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        shelf.IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public void Dependent_of_another_row_does_not_stop_the_removal()
    {
        using var context = ShelfContext.Create(DeleteBehavior.Cascade);
        var shelf = new Shelf { Id = 1 };
        context.Attach(shelf);
        context.Attach(new Item { Id = 2, ShelfId = 9 });
        context.Remove(shelf);

        context.SaveChanges();

        shelf.IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void Dependent_removed_by_the_caller_is_allowed()
    {
        using var context = ShelfContext.Create(DeleteBehavior.Restrict);
        var shelf = new Shelf { Id = 1 };
        var item = new Item { Id = 2, ShelfId = 1 };
        context.Attach(shelf);
        context.Attach(item);
        context.Remove(item);
        context.Remove(shelf);

        context.SaveChanges();

        shelf.IsDeleted.ShouldBeTrue();
        context.Entry(item).State.ShouldBe(EntityState.Deleted);
    }

    private static FakeCurrentUser Staff() =>
        new() { IsAuthenticated = true, UserId = 7, BranchId = 3 };

    private static CustomerAccount Account() =>
        new() { Id = 5, CustomerId = 5, Email = "a@example.com", CreatedAtUtc = Earlier };

    private sealed class Shelf : ISoftDelete
    {
        public int Id { get; set; }

        public bool IsDeleted { get; set; }

        public DateTime? DeletedAtUtc { get; set; }
    }

    private sealed class Item
    {
        public int Id { get; set; }

        public int? ShelfId { get; set; }
    }

    // The delete behavior is part of the model cache key, so each test gets its own model.
    private sealed class ShelfContext : DbContext
    {
        private readonly DeleteBehavior _behavior;

        private ShelfContext(DbContextOptions<ShelfContext> options, DeleteBehavior behavior)
            : base(options)
        {
            _behavior = behavior;
        }

        public static ShelfContext Create(DeleteBehavior behavior)
        {
            var options = new DbContextOptionsBuilder<ShelfContext>()
                .UseSqlServer("Server=unused;Database=unused")
                .ReplaceService<IModelCacheKeyFactory, BehaviorCacheKeyFactory>()
                .AddInterceptors(
                    new AuditInterceptor(new FakeClock(TestDbContext.Now), Staff()),
                    new SuppressSaveInterceptor())
                .Options;

            return new ShelfContext(options, behavior);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Shelf>();
            modelBuilder.Entity<Item>()
                .HasOne<Shelf>()
                .WithMany()
                .HasForeignKey(item => item.ShelfId)
                .OnDelete(_behavior);
        }

        private sealed class BehaviorCacheKeyFactory : IModelCacheKeyFactory
        {
            public object Create(DbContext context, bool designTime) =>
                (((ShelfContext)context)._behavior, designTime);
        }
    }
}
