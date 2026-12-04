using Elmahata.Application.Abstractions;
using Elmahata.Application.Settings;
using Elmahata.Application.Time;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Settings;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class BusinessCalendarProviderTests : DatabaseTest
{
    private static readonly DateOnly Day = new(2026, 1, 15);

    public BusinessCalendarProviderTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Day_starts_at_midnight_without_a_setting()
    {
        await ShouldStartAtAsync(0);
    }

    [Fact]
    public async Task Day_starts_at_the_general_setting()
    {
        await SaveAsync(null, "4");

        await ShouldStartAtAsync(4);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("24")]
    public async Task Unusable_value_means_midnight(string value)
    {
        await SaveAsync(null, value);

        await ShouldStartAtAsync(0);
    }

    [Fact]
    public async Task Branch_value_is_not_used()
    {
        var branch = new Branch { Name = "A" };

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            context.Branches.Add(branch);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await SaveAsync(null, "4");
        await SaveAsync(branch.Id, "6");
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = 7;
        Factory.CurrentUser.BranchId = branch.Id;

        await ShouldStartAtAsync(4);
    }

    [Fact]
    public async Task Changed_setting_applies_to_the_next_calendar()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SaveAsync(null, "4");
        await ShouldStartAtAsync(4);

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var setting = await context.AppSettings.SingleAsync(cancellationToken);
            setting.Value = "5";
            await context.SaveChangesAsync(cancellationToken);
        }

        await ShouldStartAtAsync(5);
    }

    private async Task SaveAsync(int? branchId, string value)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        context.AppSettings.Add(new AppSetting
        {
            BranchId = branchId,
            Key = SettingKeys.BusinessDayStartHour,
            Value = value,
        });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task ShouldStartAtAsync(int hour)
    {
        await using var scope = CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<IBusinessCalendarProvider>();

        var calendar = await provider.GetAsync(TestContext.Current.CancellationToken);

        var expected = new BusinessCalendar(Factory.Clock, hour);
        calendar.GetDayRange(Day).ShouldBe(expected.GetDayRange(Day));
    }
}
