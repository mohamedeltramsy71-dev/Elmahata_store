using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Payments;
using Elmahata.Domain.Payments;
using Elmahata.Infrastructure;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class PaymentMethodTests : DatabaseTest
{
    public PaymentMethodTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Create_update_and_list_payment_methods_record_activity()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOwnerAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<PaymentMethodService>();
        var reader = scope.ServiceProvider.GetRequiredService<PaymentMethodReader>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var created = await service.CreateAsync(
            new CreatePaymentMethodRequest { Name = "أورانج كاش", Kind = PaymentMethodKind.Wallet, DisplayOrder = 10 },
            cancellationToken);
        created.IsSuccess.ShouldBeTrue();
        created.Value.IsSystem.ShouldBeFalse();

        var duplicate = await service.CreateAsync(
            new CreatePaymentMethodRequest { Name = "أورانج كاش", Kind = PaymentMethodKind.Wallet },
            cancellationToken);
        duplicate.IsFailure.ShouldBeTrue();
        duplicate.Error.Code.ShouldBe(ErrorCodes.PaymentMethodNameTaken);

        var updated = await service.UpdateAsync(
            created.Value.Id,
            new UpdatePaymentMethodRequest
            {
                Name = "أورانج كاش مصر",
                Kind = PaymentMethodKind.Wallet,
                IsActive = false,
                DisplayOrder = 12,
            },
            cancellationToken);
        updated.IsSuccess.ShouldBeTrue();
        updated.Value.IsActive.ShouldBeFalse();

        var activeOnly = await reader.ListAsync(includeInactive: false, cancellationToken);
        activeOnly.ShouldNotContain(method => method.Id == created.Value.Id);

        var withInactive = await reader.ListAsync(includeInactive: true, cancellationToken);
        withInactive.ShouldContain(method => method.Id == created.Value.Id && !method.IsActive);

        var actions = await context.ActivityLogs
            .IgnoreQueryFilters()
            .Where(log => log.EntityType == ActivityEntityTypes.PaymentMethod)
            .Select(log => log.Action)
            .ToListAsync(cancellationToken);
        actions.ShouldBe(new[] { ActivityActions.PaymentMethodCreated, ActivityActions.PaymentMethodUpdated });
    }

    [Fact]
    public async Task System_cash_method_cannot_be_renamed_changed_in_kind_or_deactivated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOwnerAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<PaymentMethodService>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var cash = await context.PaymentMethods.SingleAsync(method => method.IsSystem, cancellationToken);

        var rename = await service.UpdateAsync(
            cash.Id,
            new UpdatePaymentMethodRequest
            {
                Name = "كاش",
                Kind = PaymentMethodKind.Cash,
                IsActive = true,
                DisplayOrder = 1,
            },
            cancellationToken);
        rename.IsFailure.ShouldBeTrue();
        rename.Error.Code.ShouldBe(ErrorCodes.SystemPaymentMethodLocked);

        var deactivate = await service.UpdateAsync(
            cash.Id,
            new UpdatePaymentMethodRequest
            {
                Name = cash.Name,
                Kind = PaymentMethodKind.Cash,
                IsActive = false,
                DisplayOrder = 1,
            },
            cancellationToken);
        deactivate.IsFailure.ShouldBeTrue();
        deactivate.Error.Code.ShouldBe(ErrorCodes.SystemPaymentMethodLocked);

        var reorder = await service.UpdateAsync(
            cash.Id,
            new UpdatePaymentMethodRequest
            {
                Name = cash.Name,
                Kind = PaymentMethodKind.Cash,
                IsActive = true,
                DisplayOrder = 5,
            },
            cancellationToken);
        reorder.IsSuccess.ShouldBeTrue();
        reorder.Value.DisplayOrder.ShouldBe(5);
    }

    private async Task SeedOwnerAsync(CancellationToken cancellationToken)
    {
        await Factory.Services.InitializeDatabaseAsync(applyMigrations: false, requireOwner: true, cancellationToken);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = await context.Users.SingleAsync(cancellationToken);
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = owner.Id;
        Factory.CurrentUser.BranchId = null;
        Factory.CurrentUser.HasAllBranchAccess = true;
    }
}
