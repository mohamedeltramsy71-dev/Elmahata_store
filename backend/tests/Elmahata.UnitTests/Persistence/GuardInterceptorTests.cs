using Elmahata.Domain.Activity;
using Elmahata.Domain.Shifts;
using Elmahata.Infrastructure.Persistence;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class GuardInterceptorTests
{
    [Fact]
    public void Activity_log_can_be_added()
    {
        using var context = TestDbContext.Create();
        context.Add(new ActivityLog { Action = "Shift.Opened", EntityType = "Shift" });

        Should.NotThrow(() => context.SaveChanges());
    }

    [Fact]
    public void Activity_log_cannot_be_changed()
    {
        using var context = TestDbContext.Create();
        var log = new ActivityLog { Id = 1 };
        context.Attach(log);
        context.Entry(log).Property(entry => entry.Reason).CurrentValue = "edited";

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Activity_log_cannot_be_deleted()
    {
        using var context = TestDbContext.Create();
        var log = new ActivityLog { Id = 1 };
        context.Attach(log);
        context.Remove(log);

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Open_shift_can_be_closed()
    {
        using var context = TestDbContext.Create();
        var shift = AttachShift(context, closed: false);
        shift.Close(1, TestDbContext.Now, 100m, 100m);

        Should.NotThrow(() => context.SaveChanges());
    }

    [Fact]
    public void Closed_shift_cannot_be_changed()
    {
        using var context = TestDbContext.Create();
        var shift = AttachShift(context, closed: true);
        context.Entry(shift).Property(entry => entry.Notes).CurrentValue = "edited";

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    [Fact]
    public void Shift_cannot_be_deleted()
    {
        using var context = TestDbContext.Create();
        var shift = AttachShift(context, closed: false);
        context.Remove(shift);

        Should.Throw<InvalidOperationException>(() => context.SaveChanges());
    }

    // Attaches a shift as if it had just been loaded from the database.
    private static Shift AttachShift(AppDbContext context, bool closed)
    {
        var shift = Shift.Open(1, 1, 1, TestDbContext.Now.AddHours(-8), 100m);

        if (closed)
        {
            shift.Close(1, TestDbContext.Now.AddHours(-1), 100m, 100m);
        }

        context.Entry(shift).Property(entry => entry.Id).CurrentValue = 1;
        context.Attach(shift);

        return shift;
    }
}
