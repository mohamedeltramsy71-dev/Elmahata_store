using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class StockCountGuardTests
{
    [Fact]
    public void New_count_can_be_added_with_its_lines()
    {
        using var context = TestDbContext.Create();
        var count = new StockCount { BranchId = 1, Status = StockCountStatus.Counting };
        count.Lines.Add(new StockCountLine { VariantId = 1 });
        context.Add(count);

        Should.NotThrow(() => context.SaveChanges());
    }

    [Fact]
    public void Open_count_and_its_lines_can_be_changed()
    {
        using var context = TestDbContext.Create();
        var line = AttachLine(context, StockCountStatus.Counting);
        line.CountedQuantity = 3;
        context.Add(new StockCountLine { StockCountId = 1, VariantId = 2 });

        Should.NotThrow(() => context.SaveChanges());
    }

    [Theory]
    [InlineData(StockCountStatus.Posted)]
    [InlineData(StockCountStatus.Cancelled)]
    public void Closing_a_count_may_save_its_lines_too(StockCountStatus status)
    {
        using var context = TestDbContext.Create();
        var line = AttachLine(context, StockCountStatus.Counting);
        line.StockCount.Status = status;
        line.Reason = "damaged";

        Should.NotThrow(() => context.SaveChanges());
    }

    [Theory]
    [InlineData(StockCountStatus.Posted)]
    [InlineData(StockCountStatus.Cancelled)]
    public void Closed_count_cannot_be_changed(StockCountStatus status)
    {
        using var context = TestDbContext.Create();
        var count = AttachCount(context, status);
        count.Notes = "edited";

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Count_cannot_be_deleted()
    {
        using var context = TestDbContext.Create();
        context.Remove(AttachCount(context, StockCountStatus.Counting));

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Line_of_a_closed_count_cannot_be_changed()
    {
        using var context = TestDbContext.Create();
        var line = AttachLine(context, StockCountStatus.Posted);
        line.CountedQuantity = 3;

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Line_of_a_closed_count_cannot_be_deleted()
    {
        using var context = TestDbContext.Create();
        context.Remove(AttachLine(context, StockCountStatus.Posted));

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Line_cannot_be_added_to_a_closed_count()
    {
        using var context = TestDbContext.Create();
        AttachCount(context, StockCountStatus.Cancelled);
        context.Add(new StockCountLine { StockCountId = 1, VariantId = 2 });

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Piece_cannot_be_scanned_into_a_closed_count()
    {
        using var context = TestDbContext.Create();
        AttachLine(context, StockCountStatus.Posted);
        context.Add(new StockCountUnit { StockCountLineId = 1, ProductUnitId = 1 });

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    private static StockCount AttachCount(AppDbContext context, StockCountStatus status)
    {
        var count = new StockCount { Id = 1, BranchId = 1, Status = status };
        context.Attach(count);

        return count;
    }

    private static StockCountLine AttachLine(AppDbContext context, StockCountStatus status)
    {
        var count = AttachCount(context, status);
        var line = new StockCountLine { Id = 1, StockCountId = count.Id, VariantId = 1 };
        context.Attach(line);

        return line;
    }
}
